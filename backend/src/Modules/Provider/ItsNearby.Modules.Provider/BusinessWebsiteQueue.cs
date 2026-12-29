using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff list of links that wait (ST-121 design §5, DEC-107), oldest first, 50 a page, keyset on
/// <c>(requestedAt, businessId)</c>, and one of them read by the list's own query, so the two can't differ. A suspended
/// or closed business is listed too, with its state: its link becomes public only when it is shown again. Staff-only
/// by the endpoint policy.
/// </summary>
public sealed class BusinessWebsiteQueue(IDbConnectionFactory database, ISearchVocabularySource vocabulary)
{
    public const int PageSize = 50;

    private const string WebsitesSql = $"""
        SELECT business.id AS businessId, business.display_name AS displayName,
               business.display_name_kn AS displayNameKn, business.approved_website_url AS approved,
               business.website_url AS asked, {BusinessWebsites.RequestedAtSql} AS requestedAt,
               business.verification_status AS verificationStatus, business.operational_status AS operationalStatus,
               {BusinessReviewFacts.Columns}
        FROM provider.businesses business
        WHERE {BusinessWebsites.WaitsSql}
          AND (@businessId::uuid IS NULL OR business.id = @businessId)
          AND (@afterId::uuid IS NULL
               OR ({BusinessWebsites.RequestedAtSql}, business.id) > (@afterSince::timestamptz, @afterId))
        ORDER BY {BusinessWebsites.RequestedAtSql}, business.id
        LIMIT @take
        """;

    public async Task<Result<Page<WebsiteReviewItemDto>>> WebsitesAsync(string? cursor, CancellationToken ct)
    {
        if (!FlagCursor.TryRead(cursor, out var after))
            return Result<Page<WebsiteReviewItemDto>>.Fail(FlagCursor.Invalid);
        var rows = await RowsAsync(new RowFilter(after, null), ct);
        var items = await ItemsAsync(rows.Take(PageSize), ct);
        var next = rows.Count > PageSize
            ? FlagCursor.Of(items[^1].RequestedAt, items[^1].BusinessId)
            : null;
        return Result<Page<WebsiteReviewItemDto>>.Ok(new Page<WebsiteReviewItemDto>(items, next));
    }

    /// <summary>One business of the list; 404 when its link doesn't wait now.</summary>
    public async Task<Result<WebsiteReviewItemDto>> WebsiteAsync(Guid businessId, CancellationToken ct)
    {
        var items = await ItemsAsync(await RowsAsync(new RowFilter(null, businessId), ct), ct);
        return items.Count == 1
            ? Result<WebsiteReviewItemDto>.Ok(items[0])
            : Result<WebsiteReviewItemDto>.Fail(BusinessWebsiteErrors.NotWaiting);
    }

    /// <summary>Where a page starts, or the one business to read.</summary>
    private sealed record RowFilter((DateTimeOffset RequestedAt, Guid BusinessId)? After, Guid? BusinessId);

    /// <summary>One more row than a page is read, so a full last page isn't followed by an empty one.</summary>
    private async Task<List<WebsiteReviewRow>> RowsAsync(RowFilter filter, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return (await connection.QueryAsync<WebsiteReviewRow>(new CommandDefinition(WebsitesSql, new
        {
            published = BranchStatuses.Published,
            businessId = filter.BusinessId,
            afterSince = filter.After?.RequestedAt.UtcDateTime,
            afterId = filter.After?.BusinessId,
            take = PageSize + 1
        }, cancellationToken: ct))).ToList();
    }

    private async Task<List<WebsiteReviewItemDto>> ItemsAsync(IEnumerable<WebsiteReviewRow> rows, CancellationToken ct)
    {
        var page = rows.ToList();
        if (page.Count == 0) return [];
        var categoryNames = (await vocabulary.GetAsync(ct)).Categories
            .ToDictionary(category => category.Id, category => category.NameEn);
        return page.Select(row => row.ToDto(categoryNames)).ToList();
    }
}

/// <summary>A waiting link as the staff list reads it.</summary>
internal sealed record WebsiteReviewRow : BusinessReviewFacts
{
    public Guid BusinessId { get; init; }
    public required string DisplayName { get; init; }
    public string? DisplayNameKn { get; init; }
    public string? Approved { get; init; }
    public required string Asked { get; init; }
    public DateTime RequestedAt { get; init; }
    public required string VerificationStatus { get; init; }
    public required string OperationalStatus { get; init; }

    public WebsiteReviewItemDto ToDto(IReadOnlyDictionary<Guid, string> categoryNames) => new(BusinessId, DisplayName,
        DisplayNameKn, Approved is null ? null : WebsiteLinkDto.Of(Approved), WebsiteLinkDto.Of(Asked),
        CaseCore.Utc(RequestedAt), VerificationStatus, OperationalStatus, BranchCount, CategoriesOf(categoryNames),
        Localities);
}
