using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A read being stored: its row's id, and what goes with each event it writes.</summary>
public sealed record StarterRead(Guid Id, string FileSha256, DateTimeOffset MapDate);

/// <summary>
/// Stores a read's steps (ST-083 design §9.2, §9.3), a batch to a transaction. Each batch locks the businesses it
/// changes or ends, in the order of their ids, and asks again whether one was claimed or suspended meanwhile: that one
/// is left as it is, and the next read decides. Sending a claim in and approving it take the same lock; starting one
/// doesn't, so a claim started at that very moment may stand on a listing that just ended, and slice 3 refuses to
/// send it in.
/// </summary>
public sealed class StarterListingWriter(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    IAuditLog audit, OutboxWriter outbox)
{
    public const int BatchSize = 200;

    /// <summary>What a scrubbed listing is called. Nobody sees it, but the column holds a name.</summary>
    public const string RemovedName = "Removed listing";

    /// <summary>
    /// The read's row and its audit row, before anything changes, so that a run that stops leaves both. The counts say
    /// what it set out to do.
    /// </summary>
    public async Task<StarterRead> BeginAsync(StarterMap map, IReadOnlyList<StarterStep> steps, CancellationToken ct)
    {
        var read = new StarterRead(ids.NewId(), map.Sha256, map.MapDate);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.starter_reads (id, file_sha256, map_date, rules_version, started_at)
            VALUES (@Id, @hash, @MapDate, @version, @now)
            """, new
        {
            read.Id, hash = Convert.FromHexString(read.FileSha256), read.MapDate,
            version = StarterPlaceRules.Version, now = clock.UtcNow
        }, transaction, cancellationToken: ct));
        await audit.WriteAsync(connection, transaction, new AuditEntry(AuditActions.StarterListingsRead,
            AuditCategories.General, AuditTargets.StarterRead, read.Id, AuditActor.System, read.Id)
        {
            ReasonCode = "MAP_READ",
            Diff = new
            {
                addedCount = CountOf(steps, StarterAction.Add), changedCount = CountOf(steps, StarterAction.Change),
                endedCount = CountOf(steps, StarterAction.End)
            }
        }, ct);
        await transaction.CommitAsync(ct);
        return read;
    }

    /// <summary>Stores the steps in their order; the answer is how many staff now decide about.</summary>
    public async Task<int> StoreAsync(StarterRead read, IReadOnlyList<StarterStep> steps, CancellationToken ct)
    {
        var skipped = 0;
        foreach (var batch in steps.Chunk(BatchSize)) skipped += await StoreBatchAsync(read, batch, ct);
        await using var connection = await database.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE provider.starter_reads SET finished_at = @now WHERE id = @Id", new { now = clock.UtcNow, read.Id },
            cancellationToken: ct));
        return skipped;
    }

    private async Task<int> StoreBatchAsync(StarterRead read, IReadOnlyList<StarterStep> batch, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new BatchWrite(connection, transaction, read, clock.UtcNow);
        var claimed = await LockAsync(write, batch, ct);
        var steps = batch.Where(step => step.Row?.Standing is not { } standing
                                        || !claimed.Contains(standing.BusinessId)).ToList();
        await ForgetAsync(write, Of(steps, StarterAction.Forget), ct);
        await EndAsync(write, Of(steps, StarterAction.End), ct);
        var added = Of(steps, StarterAction.Add).Select(step => (Step: step, BusinessId: ids.NewId())).ToList();
        await AddAsync(write, added, ct);
        await ChangeAsync(write, Of(steps, StarterAction.Change), ct);
        await RecordAsync(write, steps, added.ToDictionary(add => add.Step.Id, add => add.BusinessId), ct);
        await transaction.CommitAsync(ct);
        return batch.Count - steps.Count;
    }

    /// <summary>Those of the batch's businesses that were claimed since the plan, or that staff decide about.</summary>
    private static async Task<HashSet<Guid>> LockAsync(BatchWrite write, IReadOnlyList<StarterStep> batch,
        CancellationToken ct)
    {
        var touched = batch.Where(step => step.Action is StarterAction.Change or StarterAction.End)
            .Select(step => step.Row!.Standing!.BusinessId).Order().ToArray();
        foreach (var businessId in touched)
            await ProviderLocks.LockBusinessAsync(write.Connection, write.Transaction, businessId, ct);
        return (await write.Connection.QueryAsync<Guid>(new CommandDefinition($"""
            SELECT business.id FROM provider.businesses business
            WHERE business.id = ANY(@touched)
              AND (NOT {StarterListings.IsStarterSql} OR {StarterListings.IsWithStaffSql})
            """, new { touched, openClaims = ClaimStatuses.Open.ToArray() }, write.Transaction,
            cancellationToken: ct))).ToHashSet();
    }

    private async Task AddAsync(BatchWrite write, IReadOnlyList<(StarterStep Step, Guid BusinessId)> added,
        CancellationToken ct)
    {
        if (added.Count == 0) return;
        // PUBLISHED from the start: the switch alone decides whether anybody sees it (design §9.1).
        await write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.businesses (id, display_name, display_name_kn, slug, source, verification_status,
              publication_status, management_status, primary_category_id)
            SELECT id, name, name_kn, slug, 'ADMIN_SEEDED', 'UNVERIFIED', 'PUBLISHED', 'NEVER_MANAGED', category_id
            FROM unnest(@businessIds, @names, @namesKn, @slugs, @categoryIds)
              AS listing(id, name, name_kn, slug, category_id);

            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            SELECT business_id, category_id, true FROM unnest(@businessIds, @categoryIds)
              AS listing(business_id, category_id);

            INSERT INTO provider.branches (id, business_id, name, name_kn, location_type, public_point,
              public_address_text, locality_id, location_source, status, published_at)
            SELECT id, business_id, name, name_kn, 'STOREFRONT',
                   ST_SetSRID(ST_MakePoint(lon, lat), 4326)::geography, street, locality_id, 'OSM', 'PUBLISHED', @now
            FROM unnest(@branchIds, @businessIds, @names, @namesKn, @lats, @lons, @streets, @localityIds)
              AS listing(id, business_id, name, name_kn, lat, lon, street, locality_id);
            """, new
        {
            businessIds = added.Select(add => add.BusinessId).ToArray(),
            branchIds = added.Select(_ => ids.NewId()).ToArray(),
            names = added.Select(add => add.Step.Listing!.Name).ToArray(),
            namesKn = added.Select(add => add.Step.Listing!.NameKn).ToArray(),
            slugs = added.Select(add => BusinessSlugs.Of(add.Step.Listing!.Name, add.BusinessId)).ToArray(),
            categoryIds = added.Select(add => add.Step.Listing!.CategoryId).ToArray(),
            lats = added.Select(add => add.Step.Listing!.Lat).ToArray(),
            lons = added.Select(add => add.Step.Listing!.Lon).ToArray(),
            streets = added.Select(add => add.Step.Listing!.Street).ToArray(),
            localityIds = added.Select(add => add.Step.LocalityId!.Value).ToArray(), now = write.Now
        }, write.Transaction, cancellationToken: ct));
    }

    /// <summary>The listing shows what the map says now. Its address on our site, the slug, stays.</summary>
    private static Task ChangeAsync(BatchWrite write, IReadOnlyList<StarterStep> changed, CancellationToken ct) =>
        changed.Count == 0 ? Task.CompletedTask : write.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses business
            SET display_name = listing.name, display_name_kn = listing.name_kn,
                primary_category_id = listing.category_id
            FROM unnest(@businessIds, @names, @namesKn, @categoryIds) AS listing(id, name, name_kn, category_id)
            WHERE business.id = listing.id;

            UPDATE provider.business_categories category SET category_id = listing.category_id
            FROM unnest(@businessIds, @categoryIds) AS listing(id, category_id)
            WHERE category.business_id = listing.id AND category.is_primary;

            UPDATE provider.branches branch
            SET name = listing.name, name_kn = listing.name_kn, public_address_text = listing.street,
                public_point = ST_SetSRID(ST_MakePoint(listing.lon, listing.lat), 4326)::geography,
                locality_id = listing.locality_id
            FROM unnest(@businessIds, @names, @namesKn, @lats, @lons, @streets, @localityIds)
              AS listing(id, name, name_kn, lat, lon, street, locality_id)
            WHERE branch.business_id = listing.id;
            """, new
        {
            businessIds = changed.Select(step => step.Row!.Standing!.BusinessId).ToArray(),
            names = changed.Select(step => step.Listing!.Name).ToArray(),
            namesKn = changed.Select(step => step.Listing!.NameKn).ToArray(),
            categoryIds = changed.Select(step => step.Listing!.CategoryId).ToArray(),
            lats = changed.Select(step => step.Listing!.Lat).ToArray(),
            lons = changed.Select(step => step.Listing!.Lon).ToArray(),
            streets = changed.Select(step => step.Listing!.Street).ToArray(),
            localityIds = changed.Select(step => step.LocalityId).ToArray()
        }, write.Transaction, cancellationToken: ct));

    /// <summary>
    /// Archives the listings and scrubs them at once (design §9.6): no name, no address of its own, no place. Each
    /// writes <c>BranchUpdated</c>, as the search index keeps a title and a point of its own.
    /// </summary>
    private async Task EndAsync(BatchWrite write, IReadOnlyList<StarterStep> ended, CancellationToken ct)
    {
        if (ended.Count == 0) return;
        var branches = await write.Connection.QueryAsync<(Guid Id, Guid BusinessId, int Version)>(
            new CommandDefinition("""
            INSERT INTO provider.business_status_history
              (id, business_id, dimension, from_status, to_status, reason_code, occurred_at)
            SELECT history_id, business_id, 'PUBLICATION', 'PUBLISHED', 'ARCHIVED', rule, @now
            FROM unnest(@historyIds, @businessIds, @rules) AS ended(history_id, business_id, rule);

            UPDATE provider.businesses
            SET publication_status = 'ARCHIVED', archived_at = @now, display_name = @removedName,
                display_name_kn = NULL, slug = 'removed-' || replace(id::text, '-', '')
            WHERE id = ANY(@businessIds);

            UPDATE provider.branches
            SET status = 'ARCHIVED', archived_at = @now, name = @removedName, name_kn = NULL, public_point = NULL,
                public_address_text = NULL, locality_id = NULL
            WHERE business_id = ANY(@businessIds)
            RETURNING id, business_id, version;
            """, new
            {
                historyIds = ended.Select(_ => ids.NewId()).ToArray(),
                businessIds = ended.Select(step => step.Row!.Standing!.BusinessId).ToArray(),
                rules = ended.Select(step => step.Rule).ToArray(), now = write.Now, removedName = RemovedName
            }, write.Transaction, cancellationToken: ct));
        foreach (var branch in branches)
            await outbox.WriteAsync(write.Connection, write.Transaction, ProviderEvents.BranchUpdated, "Branch",
                branch.Id, new BranchUpdatedPayload(branch.Id, branch.BusinessId,
                    [BranchChangedFields.Status, BranchChangedFields.Name, BranchChangedFields.Location],
                    BranchStatuses.Archived, branch.Version), write.Read.Id);
    }

    private static Task ForgetAsync(BatchWrite write, IReadOnlyList<StarterStep> forgotten, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM provider.starter_places place
            USING unnest(@types, @numbers) AS gone(map_type, map_id)
            WHERE place.map_type = gone.map_type AND place.map_id = gone.map_id
            """, new
        {
            types = forgotten.Select(step => step.Id.Type).ToArray(),
            numbers = forgotten.Select(step => step.Id.Number).ToArray()
        }, write.Transaction, cancellationToken: ct));

    /// <summary>One row for each place met: what became of it, by which rule, in this read.</summary>
    private static Task RecordAsync(BatchWrite write, IReadOnlyList<StarterStep> steps,
        IReadOnlyDictionary<MapPlaceId, Guid> added, CancellationToken ct)
    {
        var rows = steps.Where(step => step.Action is StarterAction.Add or StarterAction.Change or StarterAction.Keep
            or StarterAction.End or StarterAction.LeaveOut).ToList();
        return write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.starter_places AS place (map_type, map_id, outcome, rule, read_id, business_id)
            SELECT map_type, map_id, outcome, rule, @readId, business_id
            FROM unnest(@types, @numbers, @outcomes, @rules, @businessIds)
              AS met(map_type, map_id, outcome, rule, business_id)
            ON CONFLICT (map_type, map_id) DO UPDATE
            SET outcome = excluded.outcome, rule = excluded.rule, read_id = excluded.read_id,
                business_id = excluded.business_id,
                corrected_fields = CASE WHEN excluded.business_id = place.business_id THEN place.corrected_fields
                                        ELSE '{}' END
            """, new
        {
            types = rows.Select(step => step.Id.Type).ToArray(),
            numbers = rows.Select(step => step.Id.Number).ToArray(),
            outcomes = rows.Select(OutcomeOf).ToArray(), rules = rows.Select(step => step.Rule).ToArray(),
            businessIds = rows.Select(step => step.Action switch
            {
                StarterAction.Add => added[step.Id],
                StarterAction.Change or StarterAction.Keep => step.Row!.Standing!.BusinessId,
                _ => (Guid?)null
            }).ToArray(),
            readId = write.Read.Id
        }, write.Transaction, cancellationToken: ct));
    }

    private static string OutcomeOf(StarterStep step) => step.Action switch
    {
        StarterAction.End => StarterOutcomes.Gone,
        StarterAction.LeaveOut => step.Row?.Outcome == StarterOutcomes.Gone ? StarterOutcomes.Gone
            : StarterOutcomes.LeftOut,
        _ => StarterOutcomes.Taken
    };

    private static List<StarterStep> Of(IEnumerable<StarterStep> steps, StarterAction action) =>
        steps.Where(step => step.Action == action).ToList();

    private static int CountOf(IEnumerable<StarterStep> steps, StarterAction action) =>
        steps.Count(step => step.Action == action);

    private sealed record BatchWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction, StarterRead Read,
        DateTimeOffset Now);
}
