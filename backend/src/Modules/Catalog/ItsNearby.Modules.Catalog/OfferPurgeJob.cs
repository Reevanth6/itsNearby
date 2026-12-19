using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Owner Q10 and Q20, security review S-4, S-5, S-7, S-15 (ST-060 design §23.4.1): the daily retention of offers.
/// Each run does one batch of one step in one transaction, and queues the next batch of the step, or the next step,
/// without a dedup key, so a long sweep goes on batch after batch, and the daily window starts again at the first:
/// <list type="number">
/// <item>offers of branches archived (or whose business was) more than <c>RemovedRetentionDays</c> ago become
/// REMOVED, dated by the archive, by nobody (they aren't public, so no event); SUSPENDED ones are left;</item>
/// <item>REMOVED offers past the retention that were never suspended are deleted, their price history and
/// confirmations first (the histories' foreign keys are <c>ON DELETE RESTRICT</c>);</item>
/// <item>provider items no offer references are deleted (S-5; security code review C-5: an identity PATCH leaves the
/// old item behind, and it counted toward <c>MaxItemsPerBusiness</c>);</item>
/// <item>stock and service confirmations older than <c>HistoryRetentionDays</c> are deleted;</item>
/// <item>the price history's <c>actor_user_id</c> older than that is nulled (the history itself is kept, Q20).</item>
/// </list>
/// The triggers of migration 0056 check every delete and update on the data itself, never a session flag, so this job
/// can delete only what their floors allow. Locks (§14): offer rows, then items, then history rows, each
/// <c>SKIP LOCKED</c> and never waiting; Provider is read through its contract with no lock. A row skipped because an
/// edit held it is taken by a later batch or the next day's run. Nothing is left in Search: an offer leaves its
/// document when it stops being public (slice 3).
/// <para>
/// A chain that runs past a day overlaps the next window's, which starts again at step 1 (the continuations carry no
/// dedup key). That costs repeated reads, never a wrong delete: every step selects only rows its rule still allows,
/// locks them <c>SKIP LOCKED</c>, so two chains never take the same row, and deleting or nulling what is already gone
/// changes nothing (architect review of slice 2).
/// </para>
/// </summary>
public sealed class OfferPurgeJob(CatalogJobOptions options, IArchivedBranchSource archivedBranches, JobScheduler jobs,
    IClock clock) : IJobHandler
{
    public const string JobTypeName = "catalog.purge-offers";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var step = job.PayloadAs<PurgeStep>();
        var phase = step.Phase ?? PurgePhases.ArchivedBranches;
        var afterId = step.AfterId ?? Guid.Empty;
        var next = phase switch
        {
            PurgePhases.ArchivedBranches => await RemoveArchivedAsync(job, afterId, ct),
            PurgePhases.RemovedOffers => await DeleteRemovedAsync(job, afterId, ct),
            PurgePhases.OrphanItems => await DeleteOrphanItemsAsync(job, afterId, ct),
            PurgePhases.OldConfirmations => await DeleteOldConfirmationsAsync(job, ct),
            PurgePhases.PriceActors => await ForgetPriceActorsAsync(job, ct),
            _ => throw new InvalidOperationException($"Job {job.Id} names no purge step it knows.")
        };
        if (next is not null)
            await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(JobTypeName, next), ct);
    }

    private DateTimeOffset RemovedBefore => clock.UtcNow.AddDays(-options.RemovedRetentionDays);

    private DateTimeOffset HistoryBefore => clock.UtcNow.AddDays(-options.HistoryRetentionDays);

    private int BatchSize => options.PurgeBatchSize;

    /// <summary>
    /// Step 1: a page of archived branches; their live offers become REMOVED, a batch at a time. A full batch of
    /// offers repeats the page (the moved offers no longer match), a full page moves past it, else step 2.
    /// </summary>
    private async Task<PurgeStep?> RemoveArchivedAsync(JobExecution job, Guid afterId, CancellationToken ct)
    {
        var branches = await archivedBranches.ListAsync(job.Transaction, RemovedBefore, afterId,
            BatchSize, ct);
        var removed = branches.Count == 0 ? 0 : await job.Connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE catalog.offers offer
            SET status = '{OfferStatuses.Removed}', removed_at = archived.archived_at, removed_by = NULL
            FROM unnest(@branchIds::uuid[], @archivedAts::timestamptz[]) AS archived (branch_id, archived_at),
                 (SELECT id FROM catalog.offers
                  WHERE branch_id = ANY(@branchIds)
                    AND status NOT IN ('{OfferStatuses.Removed}', '{OfferStatuses.Suspended}')
                  ORDER BY id
                  LIMIT @batchSize
                  FOR NO KEY UPDATE SKIP LOCKED) due
            WHERE offer.id = due.id AND offer.branch_id = archived.branch_id
            """, new
        {
            branchIds = branches.Select(branch => branch.BranchId).ToArray(),
            archivedAts = branches.Select(branch => branch.ArchivedAt).ToArray(), batchSize = BatchSize
        }, job.Transaction, cancellationToken: ct));
        if (removed == BatchSize) return new PurgeStep(PurgePhases.ArchivedBranches, afterId);
        return branches.Count == BatchSize
            ? new PurgeStep(PurgePhases.ArchivedBranches, branches[^1].BranchId)
            : new PurgeStep(PurgePhases.RemovedOffers, null);
    }

    /// <summary>
    /// Step 2: REMOVED offers past the retention, never suspended (S-4), in id order after the cursor, locked
    /// <c>FOR UPDATE</c> since they are deleted; their histories, then the offers.
    /// </summary>
    private async Task<PurgeStep?> DeleteRemovedAsync(JobExecution job, Guid afterId, CancellationToken ct)
    {
        var due = (await job.Connection.QueryAsync<Guid>(new CommandDefinition($"""
            SELECT id FROM catalog.offers
            WHERE status = '{OfferStatuses.Removed}' AND suspended_at IS NULL AND removed_at < @removedBefore
              AND id > @afterId
            ORDER BY id
            LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
            """, new { removedBefore = RemovedBefore, afterId, batchSize = BatchSize }, job.Transaction,
            cancellationToken: ct))).ToArray();
        if (due.Length > 0)
            await job.Connection.ExecuteAsync(new CommandDefinition("""
                DELETE FROM catalog.offer_price_history WHERE offer_id = ANY(@due);
                DELETE FROM catalog.offer_stock_confirmations WHERE offer_id = ANY(@due);
                DELETE FROM catalog.offer_service_confirmations WHERE offer_id = ANY(@due);
                DELETE FROM catalog.offers WHERE id = ANY(@due);
                """, new { due }, job.Transaction, cancellationToken: ct));
        return due.Length == BatchSize
            ? new PurgeStep(PurgePhases.RemovedOffers, due[^1])
            : new PurgeStep(PurgePhases.OrphanItems, null);
    }

    /// <summary>
    /// Step 3: provider items no offer references, in id order after the cursor. An offer write reads the item it
    /// points at <c>FOR KEY SHARE</c> (find-or-create, a named item) and its insert's foreign-key check takes the
    /// same, so an item about to be used is skipped here, never deleted under it.
    /// </summary>
    private async Task<PurgeStep?> DeleteOrphanItemsAsync(JobExecution job, Guid afterId, CancellationToken ct)
    {
        var orphans = (await job.Connection.QueryAsync<Guid>(new CommandDefinition($"""
            SELECT item.id FROM catalog.catalog_items item
            WHERE item.origin = '{CatalogSources.ProviderOrigin}' AND item.id > @afterId
              AND NOT EXISTS (SELECT 1 FROM catalog.offers offer WHERE offer.catalog_item_id = item.id)
            ORDER BY item.id
            LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
            """, new { afterId, batchSize = BatchSize }, job.Transaction, cancellationToken: ct))).ToArray();
        if (orphans.Length > 0)
            await job.Connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM catalog.catalog_items WHERE id = ANY(@orphans)", new { orphans }, job.Transaction,
                cancellationToken: ct));
        return orphans.Length == BatchSize
            ? new PurgeStep(PurgePhases.OrphanItems, orphans[^1])
            : new PurgeStep(PurgePhases.OldConfirmations, null);
    }

    /// <summary>Step 4: confirmations past the history retention, oldest ids first; a full batch repeats.</summary>
    private async Task<PurgeStep?> DeleteOldConfirmationsAsync(JobExecution job, CancellationToken ct)
    {
        var deleted = 0;
        foreach (var table in new[] { "offer_stock_confirmations", "offer_service_confirmations" })
            deleted = Math.Max(deleted, await job.Connection.ExecuteAsync(new CommandDefinition($"""
                DELETE FROM catalog.{table}
                WHERE id IN (SELECT id FROM catalog.{table}
                             WHERE confirmed_at < @historyBefore
                             ORDER BY id
                             LIMIT @batchSize
                             FOR UPDATE SKIP LOCKED)
                """, new { historyBefore = HistoryBefore, batchSize = BatchSize }, job.Transaction,
                cancellationToken: ct)));
        return deleted == BatchSize
            ? new PurgeStep(PurgePhases.OldConfirmations, null)
            : new PurgeStep(PurgePhases.PriceActors, null);
    }

    /// <summary>Step 5: the price history's actor past the history retention (S-7); a full batch repeats.</summary>
    private async Task<PurgeStep?> ForgetPriceActorsAsync(JobExecution job, CancellationToken ct)
    {
        var forgotten = await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE catalog.offer_price_history SET actor_user_id = NULL
            WHERE id IN (SELECT id FROM catalog.offer_price_history
                         WHERE actor_user_id IS NOT NULL AND occurred_at < @historyBefore
                         ORDER BY id
                         LIMIT @batchSize
                         FOR UPDATE SKIP LOCKED)
            """, new { historyBefore = HistoryBefore, batchSize = BatchSize }, job.Transaction,
            cancellationToken: ct));
        return forgotten == BatchSize ? new PurgeStep(PurgePhases.PriceActors, null) : null;
    }
}

/// <summary>
/// Where a purge run starts: its step and the keyset cursor within it. The daily window's job names neither, so it
/// starts at the first step.
/// </summary>
public sealed record PurgeStep(string? Phase, Guid? AfterId);

/// <summary>The purge's steps, in the order they run (§23.4.1's lock order: offers, items, histories).</summary>
public static class PurgePhases
{
    public const string ArchivedBranches = "ARCHIVED_BRANCHES";
    public const string RemovedOffers = "REMOVED_OFFERS";
    public const string OrphanItems = "ORPHAN_ITEMS";
    public const string OldConfirmations = "OLD_CONFIRMATIONS";
    public const string PriceActors = "PRICE_ACTORS";
}
