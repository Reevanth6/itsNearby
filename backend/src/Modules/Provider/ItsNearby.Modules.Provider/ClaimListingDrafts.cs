using System.Text.Json.Serialization;
using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What a listing says that a claimant may prepare: its name, description and website.</summary>
public sealed record ListingWords(string DisplayName, string? Description, string? Website);

/// <summary>PUT /v1/provider/claims/{id}/listing-draft: the three fields as a whole; one left out is empty.</summary>
public sealed record KeepListingDraftRequest(string? DisplayName, string? Description, string? Website);

/// <summary>
/// PROV-02.1: a claimant's private draft of the listing they claim (ST-119 design §4.3). With nothing kept yet, the
/// listing's public name and description to start from, and neither <c>keptAt</c> nor <c>version</c>.
/// </summary>
public sealed record ListingDraftDto(
    string DisplayName,
    string? Description,
    string? Website,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? KeptAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Version);

/// <summary>
/// API-40.4 <c>claimDraft</c>: what the owner wrote while their claim was checked, to use or throw away. A
/// <c>website</c> of null says that they wrote none, not that the listing's should go: they were never shown it.
/// </summary>
public sealed record ClaimDraftDto(Guid ClaimId, string DisplayName, string? Description, string? Website,
    DateTimeOffset KeptAt);

/// <summary>
/// The reads of <c>provider.claim_listing_drafts</c>. Each names the claimant, so nobody else's draft is found; staff
/// have no read of it (ST-119 design §4.1).
/// </summary>
internal static class ClaimListingDrafts
{
    /// <summary>
    /// The draft on the claim's own page, or no row for a claim that takes none: a closed one, or one on the
    /// claimant's own new business, which they change directly (API-40.4). To start from, only what customers can read:
    /// the description of a public listing, never its website: customers see none on a listing without an owner (ST-121
    /// design §6). Reads <c>@claimId</c>, <c>@caller</c> and <c>@openStatuses</c>.
    /// </summary>
    public const string OnClaimPageSql = $"""
        SELECT coalesce(draft.display_name, business.display_name) AS displayName,
               CASE WHEN draft.claim_id IS NOT NULL THEN draft.description
                    WHEN business.publication_status = 'PUBLISHED' AND business.operational_status <> 'SUSPENDED'
                    THEN business.description END AS description,
               draft.website_url AS website, draft.updated_at AS keptAt, draft.version
        FROM provider.claims claim
        JOIN provider.businesses business ON business.id = claim.business_id
        LEFT JOIN provider.claim_listing_drafts draft ON draft.claim_id = claim.id
        WHERE claim.id = @claimId AND claim.claimant_user_id = @caller AND {TakesDraftSql}
        """;

    /// <summary>The claims that take a draft: open, and on a listing that existed before. Alias <c>claim</c>.</summary>
    public const string TakesDraftSql =
        "(claim.status = ANY(@openStatuses) AND claim.claim_type <> 'NEW_BUSINESS_VERIFICATION')";

    /// <summary>What the owner of an approved claim kept, for their business profile; null when none waits.</summary>
    public static async Task<ClaimDraftDto?> OfOwnerAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid caller, Guid businessId, CancellationToken ct)
    {
        var kept = await connection.QueryFirstOrDefaultAsync<KeptDraftRow>(new CommandDefinition("""
            SELECT draft.claim_id AS claimId, draft.display_name AS displayName, draft.description,
                   draft.website_url AS website, draft.updated_at AS keptAt
            FROM provider.claim_listing_drafts draft
            JOIN provider.claims claim ON claim.id = draft.claim_id
            WHERE claim.business_id = @businessId AND claim.claimant_user_id = @caller AND claim.status = 'APPROVED'
            ORDER BY claim.closed_at DESC
            LIMIT 1
            """, new { businessId, caller }, transaction, cancellationToken: ct));
        return kept is null
            ? null
            : new ClaimDraftDto(kept.ClaimId, kept.DisplayName, kept.Description, kept.Website, Utc(kept.KeptAt));
    }

    // Npgsql reads timestamptz as a UTC DateTime.
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record KeptDraftRow(Guid ClaimId, string DisplayName, string? Description, string? Website,
        DateTime KeptAt);

    /// <summary>One row of <see cref="OnClaimPageSql"/>.</summary>
    internal sealed record OnClaimPage(string DisplayName, string? Description, string? Website, DateTime? KeptAt,
        int? Version)
    {
        public ListingDraftDto ToDto() => new(DisplayName, Description, Website,
            KeptAt is { } keptAt ? Utc(keptAt) : null, Version);
    }
}
