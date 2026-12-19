using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff list of waiting renames (ST-053 design §21.3, §22.3, §24; DEC-055): VERIFIED businesses only, archived
/// ones left out, oldest request first, 50 a page, keyset on <c>(requestedAt, businessId)</c>. Staff-only by the
/// endpoint policy. A page is one query: the localities ride in it, and the category names come from the taxonomy
/// vocabulary in memory. Nothing here reads who asked, a phone, a private address or the legal name (security §22.2).
/// </summary>
public sealed class BusinessRenameQueue(IDbConnectionFactory database, ISearchVocabularySource vocabulary)
{
    public const int PageSize = 50;

    // The localities of the business's published shops, by name: public facts (LOC-05 leaves service-area-only
    // branches out). A business has at most 50 branches, so the array is small.
    private const string RenamesSql = """
        SELECT business.id AS businessId, business.display_name AS displayName,
               business.display_name_kn AS displayNameKn, business.pending_display_name AS pendingDisplayName,
               business.pending_display_name_kn AS pendingDisplayNameKn, business.name_review_since AS requestedAt,
               business.verification_status AS verificationStatus,
               (SELECT count(*) FROM provider.branches branch
                WHERE branch.business_id = business.id AND branch.archived_at IS NULL)::int AS branchCount,
               ARRAY(SELECT category.category_id FROM provider.business_categories category
                     WHERE category.business_id = business.id
                     ORDER BY category.is_primary DESC, category.category_id) AS categoryIds,
               ARRAY(SELECT DISTINCT locality.name_en FROM provider.branches branch
                     JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
                     WHERE branch.business_id = business.id AND branch.status = @published
                       AND branch.location_type <> 'SERVICE_AREA_ONLY'
                     ORDER BY locality.name_en) AS localities,
               business.previous_display_name AS previousDisplayName,
               business.previous_display_name_kn AS previousDisplayNameKn,
               business.previous_name_replaced_at AS previousNameReplacedAt
        FROM provider.businesses business
        WHERE business.name_review_since IS NOT NULL AND business.verification_status = @verified
          AND business.archived_at IS NULL
          AND (@businessId::uuid IS NULL OR business.id = @businessId)
          AND (@afterId::uuid IS NULL
               OR (business.name_review_since, business.id) > (@afterSince::timestamptz, @afterId))
        ORDER BY business.name_review_since, business.id
        LIMIT @take
        """;

    /// <summary>Design §21.3: the waiting renames.</summary>
    public async Task<Result<Page<RenameReviewItemDto>>> RenamesAsync(string? cursor, CancellationToken ct)
    {
        if (!FlagCursor.TryRead(cursor, out var after))
            return Result<Page<RenameReviewItemDto>>.Fail(FlagCursor.Invalid);
        var rows = await RowsAsync(new RowFilter(after, null), ct);
        var items = await ItemsAsync(rows.Take(PageSize), ct);
        var next = rows.Count > PageSize
            ? FlagCursor.Of(items[^1].RequestedAt, items[^1].BusinessId)
            : null;
        return Result<Page<RenameReviewItemDto>>.Ok(new Page<RenameReviewItemDto>(items, next));
    }

    /// <summary>
    /// One business of the list, read by the list's own query so the two can't differ; 404 when it isn't in the list
    /// now (unknown, archived, not VERIFIED, or nothing waiting).
    /// </summary>
    public async Task<Result<RenameReviewItemDto>> RenameAsync(Guid businessId, CancellationToken ct)
    {
        var items = await ItemsAsync(await RowsAsync(new RowFilter(null, businessId), ct), ct);
        return items.Count == 1
            ? Result<RenameReviewItemDto>.Ok(items[0])
            : Result<RenameReviewItemDto>.Fail(BusinessRenameErrors.NotWaiting);
    }

    /// <summary>Where a page starts, or the one business to read.</summary>
    private sealed record RowFilter((DateTimeOffset RequestedAt, Guid BusinessId)? After, Guid? BusinessId);

    /// <summary>One more row than a page is read, so a full last page isn't followed by an empty one.</summary>
    private async Task<List<RenameReviewRow>> RowsAsync(RowFilter filter, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return (await connection.QueryAsync<RenameReviewRow>(new CommandDefinition(RenamesSql, new
        {
            published = BranchStatuses.Published,
            verified = VerificationStatuses.Verified,
            businessId = filter.BusinessId,
            afterSince = filter.After?.RequestedAt.UtcDateTime,
            afterId = filter.After?.BusinessId,
            take = PageSize + 1
        }, cancellationToken: ct))).ToList();
    }

    private async Task<List<RenameReviewItemDto>> ItemsAsync(IEnumerable<RenameReviewRow> rows,
        CancellationToken ct)
    {
        var page = rows.ToList();
        if (page.Count == 0) return [];
        var categoryNames = (await vocabulary.GetAsync(ct)).Categories
            .ToDictionary(category => category.Id, category => category.NameEn);
        return page.Select(row => row.ToDto(categoryNames)).ToList();
    }
}

/// <summary>
/// A waiting rename as the staff list reads it. Properties, not a constructor: Dapper reports an array column as
/// System.Array, which matches no constructor.
/// </summary>
internal sealed record RenameReviewRow
{
    public Guid BusinessId { get; init; }
    public required string DisplayName { get; init; }
    public string? DisplayNameKn { get; init; }
    public required string PendingDisplayName { get; init; }
    public string? PendingDisplayNameKn { get; init; }
    public DateTime RequestedAt { get; init; }
    public required string VerificationStatus { get; init; }
    public int BranchCount { get; init; }
    public Guid[] CategoryIds { get; init; } = [];
    public string[] Localities { get; init; } = [];
    public string? PreviousDisplayName { get; init; }
    public string? PreviousDisplayNameKn { get; init; }
    public DateTime? PreviousNameReplacedAt { get; init; }

    /// <summary>A category the vocabulary doesn't show (made inactive) is left out: customers don't see it.</summary>
    public RenameReviewItemDto ToDto(IReadOnlyDictionary<Guid, string> categoryNames) => new(BusinessId,
        new RenameNamesDto(DisplayName, DisplayNameKn), new RenameNamesDto(PendingDisplayName, PendingDisplayNameKn),
        Utc(RequestedAt), VerificationStatus, BranchCount,
        CategoryIds.Where(categoryNames.ContainsKey).Select(id => categoryNames[id]).ToList(), Localities,
        // ck_business_previous_name_together sets the time whenever a previous name is kept.
        PreviousDisplayName is { } previous
            ? new PreviousNamesDto(previous, PreviousDisplayNameKn, Utc(PreviousNameReplacedAt.GetValueOrDefault()))
            : null);

    private static DateTimeOffset Utc(DateTime time) => new(DateTime.SpecifyKind(time, DateTimeKind.Utc));
}
