using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff lists of flagged branches (ST-051 design §26.3, §31; security S-17, S-18): oldest flag first, 50 a page,
/// archived branches and businesses left out. Staff-only by the endpoint policy. A page costs a fixed number of
/// queries, whatever its size (architect F7): the rows, their last 5 changes in one LATERAL read, the contact list's
/// phones in one more, and one Identity call for the roles of every change's author. Neither list reads a private
/// address, and the location list leaves service-area-only branches out (LOC-05).
/// </summary>
public sealed class BranchReviewQueue(IDbConnectionFactory database, IProviderRoles roles)
{
    public const int PageSize = 50;

    /// <summary>How many of a branch's changes the lists show (design §26.3).</summary>
    public const int RecentChangeCount = 5;

    /// <summary>The window of 01 §4.4's and §4.5's change limits.</summary>
    public const int ChangeWindowDays = 30;

    private const string BranchColumns = """
        branch.id AS branchId, branch.name AS branchName, branch.business_id AS businessId,
        business.display_name AS businessName, branch.status, branch.location_type AS locationType, branch.version
        """;

    private const string LocationsSql = $"""
        SELECT {BranchColumns}, branch.location_review_reason AS reason, branch.location_review_since AS flaggedSince,
               ST_Y(branch.public_point::geometry) AS publicLat, ST_X(branch.public_point::geometry) AS publicLon,
               branch.public_address_text AS publicAddressText, locality.name_en AS publicLocalityName,
               branch.pincode AS publicPincode, branch.location_source AS publicSource,
               branch.location_accuracy_m AS publicAccuracyM,
               ST_Y(branch.pending_public_point::geometry) AS pendingLat,
               ST_X(branch.pending_public_point::geometry) AS pendingLon,
               branch.pending_public_address_text AS pendingAddressText,
               pending_locality.name_en AS pendingLocalityName, branch.pending_pincode AS pendingPincode,
               branch.pending_location_source AS pendingSource, branch.pending_location_accuracy_m AS pendingAccuracyM,
               round(ST_Distance(branch.public_point, branch.pending_public_point))::int AS distanceMetres,
               (SELECT count(*) FROM provider.branch_location_changes change
                WHERE change.branch_id = branch.id
                  AND change.occurred_at > now() - make_interval(days => @windowDays))::int AS changesIn30Days
        FROM provider.branches branch
        JOIN provider.businesses business ON business.id = branch.business_id
        LEFT JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
        LEFT JOIN taxonomy.v_public_localities pending_locality
          ON pending_locality.locality_id = branch.pending_locality_id
        WHERE branch.location_review_reason IS NOT NULL AND branch.location_type <> 'SERVICE_AREA_ONLY'
          AND branch.archived_at IS NULL AND business.archived_at IS NULL
          AND (@branchId::uuid IS NULL OR branch.id = @branchId)
          AND (@afterId::uuid IS NULL
               OR (branch.location_review_since, branch.id) > (@afterSince::timestamptz, @afterId))
        ORDER BY branch.location_review_since, branch.id
        LIMIT @take
        """;

    private const string ContactsSql = $"""
        SELECT {BranchColumns}, branch.contact_review_reason AS reason, branch.contact_review_since AS flaggedSince,
               (SELECT count(*) FROM provider.branch_contact_changes change
                WHERE change.branch_id = branch.id
                  AND change.occurred_at > now() - make_interval(days => @windowDays))::int AS changesIn30Days
        FROM provider.branches branch
        JOIN provider.businesses business ON business.id = branch.business_id
        WHERE branch.contact_review_reason IS NOT NULL
          AND branch.archived_at IS NULL AND business.archived_at IS NULL
          AND (@branchId::uuid IS NULL OR branch.id = @branchId)
          AND (@afterId::uuid IS NULL
               OR (branch.contact_review_since, branch.id) > (@afterSince::timestamptz, @afterId))
        ORDER BY branch.contact_review_since, branch.id
        LIMIT @take
        """;

    private const string LocationChangesSql = """
        SELECT recent.branch_id AS branchId, recent.occurred_at AS occurredAt, recent.location_source AS source,
               recent.moved_m AS movedMetres, recent.review_reason AS reason, recent.actor_user_id AS actorUserId
        FROM unnest(@branchIds::uuid[]) AS page(branch_id)
        CROSS JOIN LATERAL (
          SELECT change.* FROM provider.branch_location_changes change
          WHERE change.branch_id = page.branch_id
          ORDER BY change.occurred_at DESC, change.id DESC
          LIMIT @recent) recent
        ORDER BY recent.branch_id, recent.occurred_at DESC, recent.id DESC
        """;

    private const string ContactChangesSql = """
        SELECT recent.branch_id AS branchId, recent.occurred_at AS occurredAt,
               recent.previous_phones AS previousPhones, recent.actor_user_id AS actorUserId
        FROM unnest(@branchIds::uuid[]) AS page(branch_id)
        CROSS JOIN LATERAL (
          SELECT change.* FROM provider.branch_contact_changes change
          WHERE change.branch_id = page.branch_id
          ORDER BY change.occurred_at DESC, change.id DESC
          LIMIT @recent) recent
        ORDER BY recent.branch_id, recent.occurred_at DESC, recent.id DESC
        """;

    /// <summary>The public phones customers see now, in the branch read's order (primary first, then value).</summary>
    private const string PhonesSql = """
        SELECT branch_id AS branchId, value FROM provider.branch_contacts
        WHERE branch_id = ANY(@branchIds) AND kind = 'PHONE' AND is_public
        ORDER BY branch_id, is_primary DESC, value
        """;

    /// <summary>Design §26.3: branches whose location waits for staff.</summary>
    public async Task<Result<Page<LocationReviewItemDto>>> LocationsAsync(string? cursor, CancellationToken ct)
    {
        if (!FlagCursor.TryRead(cursor, out var after))
            return Result<Page<LocationReviewItemDto>>.Fail(FlagCursor.Invalid);
        var (rows, items) = await LocationItemsAsync(new RowFilter(after, null), ct);
        return Result<Page<LocationReviewItemDto>>.Ok(new Page<LocationReviewItemDto>(items, NextOf(rows, items)));
    }

    /// <summary>
    /// One branch of the location list, read by the list's own query so the two can't differ; 404 when it isn't in
    /// the list now (unknown, archived, service-area-only, or no longer flagged).
    /// </summary>
    public async Task<Result<LocationReviewItemDto>> LocationAsync(Guid branchId, CancellationToken ct) =>
        SingleOf((await LocationItemsAsync(new RowFilter(null, branchId), ct)).Items);

    /// <summary>Design §26.3: branches flagged for a phone change past the 30-day limit (DEC-050).</summary>
    public async Task<Result<Page<ContactReviewItemDto>>> ContactsAsync(string? cursor, CancellationToken ct)
    {
        if (!FlagCursor.TryRead(cursor, out var after))
            return Result<Page<ContactReviewItemDto>>.Fail(FlagCursor.Invalid);
        var (rows, items) = await ContactItemsAsync(new RowFilter(after, null), ct);
        return Result<Page<ContactReviewItemDto>>.Ok(new Page<ContactReviewItemDto>(items, NextOf(rows, items)));
    }

    /// <summary>One branch of the phone list, by the list's own query; 404 when it isn't in the list now.</summary>
    public async Task<Result<ContactReviewItemDto>> ContactAsync(Guid branchId, CancellationToken ct) =>
        SingleOf((await ContactItemsAsync(new RowFilter(null, branchId), ct)).Items);

    /// <summary>Where a page starts, or the one branch to read.</summary>
    private sealed record RowFilter((DateTimeOffset FlaggedSince, Guid BranchId)? After, Guid? BranchId);

    private async Task<(IReadOnlyList<ReviewedBranchRow> Rows, List<LocationReviewItemDto> Items)>
        LocationItemsAsync(RowFilter filter, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = await RowsAsync<LocationReviewRow>(connection, LocationsSql, filter, ct);
        var page = rows.Take(PageSize).ToList();
        var changes = await RecentChangesAsync<LocationChangeRow>(connection, LocationChangesSql, page, ct);
        var holdings = await HoldingsAsync(connection, page, changes.Select(change => change.ActorUserId), ct);
        var items = page.Select(row => row.ToDto(changes.Where(change => change.BranchId == row.BranchId)
            .Select(change => change.ToDto(ActorRoles.Of(holdings, change.ActorUserId, row.BusinessId, row.BranchId)))
            .ToList())).ToList();
        return (rows, items);
    }

    private async Task<(IReadOnlyList<ReviewedBranchRow> Rows, List<ContactReviewItemDto> Items)>
        ContactItemsAsync(RowFilter filter, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = await RowsAsync<ContactReviewRow>(connection, ContactsSql, filter, ct);
        var page = rows.Take(PageSize).ToList();
        var changes = await RecentChangesAsync<ContactChangeRow>(connection, ContactChangesSql, page, ct);
        var phones = (await connection.QueryAsync<(Guid BranchId, string Value)>(new CommandDefinition(PhonesSql,
            new { branchIds = page.Select(row => row.BranchId).ToArray() }, cancellationToken: ct))).ToList();
        var holdings = await HoldingsAsync(connection, page, changes.Select(change => change.ActorUserId), ct);
        var items = page.Select(row => row.ToDto(
            phones.Where(phone => phone.BranchId == row.BranchId).Select(phone => phone.Value).ToList(),
            changes.Where(change => change.BranchId == row.BranchId)
                .Select(change =>
                    change.ToDto(ActorRoles.Of(holdings, change.ActorUserId, row.BusinessId, row.BranchId)))
                .ToList())).ToList();
        return (rows, items);
    }

    private static Result<TItem> SingleOf<TItem>(List<TItem> items) =>
        items.Count == 1 ? Result<TItem>.Ok(items[0]) : Result<TItem>.Fail(BranchReviewErrors.NotFlagged);

    /// <summary>One more row than a page is read, so a full last page isn't followed by an empty one.</summary>
    private static async Task<IReadOnlyList<TRow>> RowsAsync<TRow>(NpgsqlConnection connection,
        string sql, RowFilter filter, CancellationToken ct) where TRow : ReviewedBranchRow =>
        (await connection.QueryAsync<TRow>(new CommandDefinition(sql, new
        {
            afterSince = filter.After?.FlaggedSince.UtcDateTime,
            afterId = filter.After?.BranchId,
            branchId = filter.BranchId,
            take = PageSize + 1,
            windowDays = ChangeWindowDays
        }, cancellationToken: ct))).ToList();

    private static string? NextOf<TItem>(IReadOnlyList<ReviewedBranchRow> rows, IReadOnlyList<TItem> page) =>
        rows.Count > page.Count ? FlagCursor.Of(rows[page.Count - 1].FlaggedSinceUtc, rows[page.Count - 1].BranchId)
            : null;

    /// <summary>The last changes of every branch of the page, in one query (architect F7).</summary>
    private static async Task<IReadOnlyList<TChange>> RecentChangesAsync<TChange>(NpgsqlConnection connection,
        string sql, IEnumerable<ReviewedBranchRow> page, CancellationToken ct) =>
        (await connection.QueryAsync<TChange>(new CommandDefinition(sql, new
        {
            branchIds = page.Select(row => row.BranchId).ToArray(),
            recent = RecentChangeCount
        }, cancellationToken: ct))).ToList();

    /// <summary>
    /// Every role the page's change authors hold on the page's businesses, in one Identity call on this connection
    /// (architect F7, ARC-02.1); the authors' ids never leave the server.
    /// </summary>
    private Task<IReadOnlyList<ProviderRoleHolding>> HoldingsAsync(NpgsqlConnection connection,
        IEnumerable<ReviewedBranchRow> page, IEnumerable<Guid?> actorIds, CancellationToken ct) =>
        roles.HoldingsAsync(connection, actorIds.OfType<Guid>().Distinct().ToList(),
            page.Select(row => row.BusinessId).Distinct().ToList(), ct);
}
