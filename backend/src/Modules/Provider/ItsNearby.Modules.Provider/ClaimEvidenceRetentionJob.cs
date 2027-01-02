using System.Diagnostics;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// OD-11, PROV-02.3, DEC-099: a claim's papers and words are kept for a time after it closes
/// (<see cref="ClaimRetention.KeepUntilSql"/>), then deleted together, daily (ARC-04.8). First each closed claim's
/// evidence is given its <c>retention_until</c>, and a claim reopened by an appeal has it cleared. Then the claimants
/// with something due take turns, the longest due first, each under the claimant lock that attach takes: the encrypted
/// reference is removed and <c>purged_at</c> set, the files no unpurged row holds go to Media in one
/// ClaimEvidencePurged (Media deletes the objects), and the claim's words go (<see cref="ClaimWordsPurge"/>). Rounds
/// repeat until nothing is due or the run's time is up, so one account with thousands of claims can't hold up the
/// others (security review ST-116 S-5). Last, what claimants prepared for a listing goes when its own, shorter time is
/// over (ST-119 design §4.6), and the staff's views of papers that no rule reads any more (BUG-108).
/// </summary>
public sealed class ClaimEvidenceRetentionJob(OutboxWriter outbox, ClaimReviewOptions review, IAuditLog audit,
    ILogger<ClaimEvidenceRetentionJob> logger) : IJobHandler
{
    public const string JobTypeName = "provider.claim-evidence-retention";
    private const string ClaimAggregate = "Claim";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    private readonly ClaimWordsPurge words = new(review, audit);

    public string JobType => JobTypeName;

    /// <summary>
    /// No round starts after this: a run that outlives the job's 5-minute lease is rolled back whole, and would delete
    /// nothing, day after day (security review ST-116 C-6). What is left waits for the next run.
    /// </summary>
    internal TimeSpan LastRoundStartsWithin { get; init; } = TimeSpan.FromMinutes(2);

    internal int ClaimantsPerRound { get; init; } = 100;

    /// <summary>The papers, and the claims with words, that one claimant's turn takes at most.</summary>
    internal int RowsPerTurn { get; init; } = 50;

    /// <summary>The listing drafts one run deletes at most; the gauge shows a backlog.</summary>
    internal int ListingDraftsPerRun { get; init; } = 1000;

    /// <summary>The staff views one run deletes at most; the rest go with the next runs.</summary>
    internal int ViewsPerRun { get; init; } = 10_000;

    /// <summary>True when an evidence row of this file was purged: Media may be deleting it.</summary>
    public static async Task<bool> IsPurgedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid mediaAssetId, CancellationToken ct) =>
        await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.claim_evidence
                           WHERE media_asset_id = @mediaAssetId AND purged_at IS NOT NULL)
            """, new { mediaAssetId }, transaction, cancellationToken: ct));

    /// <remarks>
    /// BUG-022 (CS-45): the job never waits on a lock while it holds rows. The stamp's row locks last to the commit,
    /// and the claimant's paths and the moderator's decision take claimant locks, claim rows and evidence rows in their
    /// own orders, so the job skips a row another transaction holds, and only tries each claimant's lock: what it
    /// couldn't take waits for the next run. No path holding such a lock waits on something the job must have. Skipped
    /// claimants and held rows are counted in the log, and the gauges (<see cref="ClaimEvidenceRetentionGauge"/>) show
    /// a backlog or one skipped day after day.
    /// </remarks>
    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var heldRows = await StampAsync(job, ct);
        if (heldRows > 0)
            logger.LogInformation("Claim evidence retention left {HeldRows} held rows to date on the next run",
                heldRows);
        var skipped = new List<Guid>();
        var startedAt = Stopwatch.GetTimestamp();
        List<Guid> claimants;
        do
        {
            claimants = await DueClaimantsAsync(job, skipped, ct);
            foreach (var claimant in claimants)
                if (!await TakeTurnAsync(job, claimant, ct)) skipped.Add(claimant);
        } while (claimants.Count > 0 && Stopwatch.GetElapsedTime(startedAt) < LastRoundStartsWithin);
        if (skipped.Count > 0)
            logger.LogInformation("Claim evidence retention left {SkippedClaimants} busy claimants for the next run",
                skipped.Count);
        await DeleteListingDraftsAsync(job, ct);
        await DeleteSpentViewsAsync(job, ct);
    }

    /// <summary>
    /// BUG-108: a file that staff opened can't be taken back by its owner, and staff delete only a file they opened, so
    /// the record of an opening stays as long as the file. What goes, after the day that the hourly limit may need: a
    /// view never used, and any view of a file that is purged. A row another transaction holds is skipped (BUG-022).
    /// </summary>
    private Task DeleteSpentViewsAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition("""
            WITH spent AS MATERIALIZED (
              SELECT viewed.id
              FROM provider.evidence_views viewed
              JOIN provider.claim_evidence evidence ON evidence.id = viewed.evidence_id
              WHERE viewed.created_at < now() - interval '1 day'
                AND (viewed.used_at IS NULL OR evidence.purged_at IS NOT NULL)
              ORDER BY viewed.created_at, viewed.id
              LIMIT @ViewsPerRun
              FOR UPDATE OF viewed SKIP LOCKED)
            DELETE FROM provider.evidence_views viewed USING spent WHERE viewed.id = spent.id
            """, new { ViewsPerRun }, job.Transaction, cancellationToken: ct));

    /// <summary>
    /// ST-119 design §4.6: the drafts whose time is over, the longest due first. Near the end of the run, so a
    /// person who throws theirs away meanwhile waits only for the staff views' short step and the commit; a row
    /// they hold is skipped (BUG-022).
    /// </summary>
    private Task DeleteListingDraftsAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition($"""
            WITH due AS MATERIALIZED (
              SELECT draft.claim_id
              FROM provider.claim_listing_drafts draft
              JOIN provider.claims claim ON claim.id = draft.claim_id
              WHERE {ClaimRetention.ListingDraftKeepUntilSql} < now()
              ORDER BY {ClaimRetention.ListingDraftKeepUntilSql}, draft.claim_id
              LIMIT @ListingDraftsPerRun
              FOR UPDATE OF draft SKIP LOCKED)
            DELETE FROM provider.claim_listing_drafts draft USING due WHERE draft.claim_id = due.claim_id
            """, ClaimRetention.Parameters(review, new { ListingDraftsPerRun }), job.Transaction,
            cancellationToken: ct));

    /// <summary>Who has papers or words due, the longest due first; not who was skipped earlier in this run.</summary>
    private async Task<List<Guid>> DueClaimantsAsync(JobExecution job, List<Guid> skipped, CancellationToken ct) =>
        (await job.Connection.QueryAsync<Guid>(new CommandDefinition($"""
            SELECT due.claimant_user_id
            FROM (SELECT claim.claimant_user_id, evidence.retention_until AS due_since
                  FROM provider.claim_evidence evidence
                  JOIN provider.claims claim ON claim.id = evidence.claim_id
                  WHERE evidence.purged_at IS NULL AND evidence.retention_until < now() AND claim.closed_at IS NOT NULL
                  UNION ALL
                  SELECT claim.claimant_user_id, claim.closed_at + make_interval(days => period.days)
                  FROM {ClaimRetention.PeriodsSql}
                  JOIN provider.claims claim ON claim.status = period.status
                    AND claim.closed_at < now() - make_interval(days => period.days)
                  WHERE {ClaimRetention.HasWordsSql}) due
            WHERE due.claimant_user_id <> ALL(@skipped)
            GROUP BY due.claimant_user_id
            ORDER BY min(due.due_since), due.claimant_user_id
            LIMIT @ClaimantsPerRound
            """, ClaimRetention.Parameters(review, new { skipped, ClaimantsPerRound }), job.Transaction,
            cancellationToken: ct))).ToList();

    /// <summary>
    /// Dates every closed claim's unpurged evidence, and undates a claim an appeal reopened. A row whose date is
    /// already right isn't written, nor locked: the CTE, run once (<c>MATERIALIZED</c>), picks only rows whose date
    /// changes and locks them <c>FOR NO KEY UPDATE SKIP LOCKED</c> (a view's foreign key can still take its key
    /// share; a row another transaction holds is left for the next run, BUG-022), and the update joins on the id
    /// alone, so it writes only rows the CTE holds and never waits. A row left undated, or with an old date, is safe:
    /// the date only finds who is due, and the purge works it out again. Evidence is a few rows per claim, so this
    /// reads every unpurged row once a day (bound it before growth volume; ADR-02).
    /// </summary>
    /// <returns>How many rows needed a new date but were held by another transaction (security ST-093 S-1).</returns>
    private Task<long> StampAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteScalarAsync<long>(new CommandDefinition($"""
            WITH due AS (
              SELECT evidence.id, evidence.retention_until AS current_until,
                     {ClaimRetention.KeepUntilSql} AS retention_until
              FROM provider.claim_evidence evidence
              JOIN provider.claims claim ON claim.id = evidence.claim_id
              WHERE evidence.purged_at IS NULL),
            dated AS MATERIALIZED (
              SELECT evidence.id, due.retention_until
              FROM provider.claim_evidence evidence
              JOIN due ON due.id = evidence.id
              WHERE due.current_until IS DISTINCT FROM due.retention_until
              FOR NO KEY UPDATE OF evidence SKIP LOCKED),
            updated AS (
              UPDATE provider.claim_evidence evidence SET retention_until = dated.retention_until
              FROM dated
              WHERE evidence.id = dated.id
              RETURNING evidence.id)
            SELECT (SELECT count(*) FROM due WHERE due.current_until IS DISTINCT FROM due.retention_until)
                   - (SELECT count(*) FROM updated)
            """, ClaimRetention.Parameters(review), job.Transaction, cancellationToken: ct));

    /// <summary>
    /// One claimant's turn: false when their lock is busy or another transaction holds all that is due (left for the
    /// next run, BUG-022). The claimant lock first (the order of attach), then the rows, their time worked out again
    /// under it: a claim reopened since the stamp keeps its papers and its words (security review ST-116 C-5).
    /// </summary>
    /// <remarks>
    /// A turn stands alone in the run's transaction: a note that the guard of migration 0079 refuses to blank (one with
    /// a date that can't be) would else undo everybody's deletions, each day again. That turn is undone and told in the
    /// log, and the gauges show what stays.
    /// </remarks>
    private async Task<bool> TakeTurnAsync(JobExecution job, Guid claimant, CancellationToken ct)
    {
        const string turn = "claimant_turn";
        if (!await ProviderLocks.TryLockClaimantAsync(job.Connection, job.Transaction, claimant, ct)) return false;
        await job.Transaction.SaveAsync(turn, ct);
        try
        {
            var papers = await PurgeAsync(job, claimant, ct);
            var claims = await words.DeleteAsync(job, claimant, RowsPerTurn, ct);
            await job.Transaction.ReleaseAsync(turn, ct);
            return papers + claims > 0;
        }
        catch (PostgresException refusal) when (refusal.SqlState == PostgresErrorCodes.RaiseException)
        {
            await job.Transaction.RollbackAsync(turn, ct);
            logger.LogError(refusal, "Claim evidence retention could not delete what one claimant has due");
            return false;
        }
    }

    /// <returns>How many of the claimant's papers were purged.</returns>
    private async Task<int> PurgeAsync(JobExecution job, Guid claimant, CancellationToken ct)
    {
        var purged = (await job.Connection.QueryAsync<PurgedEvidence>(new CommandDefinition($"""
            WITH due AS MATERIALIZED (
              SELECT evidence.id, claim.business_id
              FROM provider.claim_evidence evidence
              JOIN provider.claims claim ON claim.id = evidence.claim_id
              WHERE claim.claimant_user_id = @claimant AND evidence.purged_at IS NULL
                AND {ClaimRetention.KeepUntilSql} < now()
              ORDER BY claim.closed_at, evidence.id
              LIMIT @RowsPerTurn
              FOR NO KEY UPDATE OF evidence SKIP LOCKED),
            purged AS (
              UPDATE provider.claim_evidence evidence
              SET purged_at = now(), reference_ciphertext = NULL, key_version = NULL
              FROM due
              WHERE evidence.id = due.id
              RETURNING evidence.id, evidence.claim_id, due.business_id, evidence.media_asset_id)
            SELECT purged.id, purged.claim_id AS claimId, purged.business_id AS businessId,
                   purged.media_asset_id AS mediaAssetId,
                   purged.media_asset_id IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM provider.claim_evidence kept
                                   WHERE kept.media_asset_id = purged.media_asset_id AND kept.purged_at IS NULL
                                     AND kept.id <> ALL(SELECT id FROM purged)) AS isReleased
            FROM purged
            ORDER BY purged.id
            """, ClaimRetention.Parameters(review, new { claimant, RowsPerTurn }), job.Transaction,
            cancellationToken: ct))).ToList();
        foreach (var evidence in purged) await AuditPurgedAsync(job, evidence, ct);
        // A fixed order, so a retried run publishes the same payload (the uuid text order, as Postgres sorts it).
        var released = purged.Where(evidence => evidence.IsReleased).Select(evidence => evidence.MediaAssetId!.Value)
            .Distinct().OrderBy(id => id.ToString(), StringComparer.Ordinal).ToList();
        if (released.Count > 0)
            await outbox.WriteAsync(job.Connection, job.Transaction, ProviderEvents.ClaimEvidencePurged, ClaimAggregate,
                // A scheduled run has no correlation id: the job itself is the cause.
                claimant, new ClaimEvidencePurgedPayload(claimant, released), job.Id);
        return purged.Count;
    }

    /// <summary>ARC-05.1 / OD-11: what the retention removed, by no person, in the purge's transaction.</summary>
    private Task AuditPurgedAsync(JobExecution job, PurgedEvidence evidence, CancellationToken ct) =>
        audit.WriteAsync(job.Connection, job.Transaction, new AuditEntry(AuditActions.EvidencePurged,
            AuditCategories.Privacy, AuditTargets.Evidence, evidence.Id, AuditActor.System,
            job.CorrelationId.GetValueOrDefault(job.Id))
        {
            BusinessId = evidence.BusinessId, Diff = new { evidence.ClaimId, evidence.MediaAssetId }
        }, ct);

    private sealed record PurgedEvidence(Guid Id, Guid ClaimId, Guid BusinessId, Guid? MediaAssetId,
        bool IsReleased);
}
