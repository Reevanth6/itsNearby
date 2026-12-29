using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A business's row as API-40.4 reads it (ST-053 design §17.2, §21.2): the fields, the states, the waiting rename and
/// the count of branches not archived. Properties, not a constructor: Dapper reports an array column as System.Array,
/// which matches no constructor.
/// </summary>
internal sealed record BusinessProfileRow
{
    public Guid Id { get; init; }
    public Guid? CreatedBy { get; init; }
    public required string DisplayName { get; init; }
    public string? DisplayNameKn { get; init; }
    public string? LegalName { get; init; }
    public Guid PrimaryCategoryId { get; init; }
    public Guid[] CategoryIds { get; init; } = [];
    public string? Description { get; init; }

    /// <summary>The link the owner asked for; customers get <see cref="ApprovedWebsite"/> (ST-121).</summary>
    public string? Website { get; init; }
    public string? ApprovedWebsite { get; init; }
    public bool IsWebsiteWaiting { get; init; }
    public required string VerificationStatus { get; init; }
    public required string PublicationStatus { get; init; }
    public required string ManagementStatus { get; init; }
    public required string OperationalStatus { get; init; }
    public string? OperationalReasonCode { get; init; }
    // Npgsql reads a `date` as DateOnly (developer notes, section 2).
    public DateOnly? ReopensOn { get; init; }
    public string? PendingDisplayName { get; init; }
    public string? PendingDisplayNameKn { get; init; }
    public DateTime? NameReviewSince { get; init; }
    public int BranchCount { get; init; }
    // The shops customers can see, for the closing sheet's count (ST-053 UX review U13).
    public int PublishedBranchCount { get; init; }
    public int Version { get; init; }

    /// <summary>
    /// The business, or null when there is none or it is archived; in a write, locked <c>FOR NO KEY UPDATE</c> as
    /// <see cref="ProviderScope.BusinessAsync"/> locks it, so every check and the answer read one row.
    /// </summary>
    public static Task<BusinessProfileRow?> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid businessId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<BusinessProfileRow>(new CommandDefinition($"""
            SELECT business.id, business.created_by AS createdBy,
                   business.display_name AS displayName, business.display_name_kn AS displayNameKn,
                   business.legal_name AS legalName, business.primary_category_id AS primaryCategoryId,
                   ARRAY(SELECT category.category_id FROM provider.business_categories category
                         WHERE category.business_id = business.id
                         ORDER BY category.is_primary DESC, category.category_id) AS categoryIds,
                   business.description, business.website_url AS website,
                   business.approved_website_url AS approvedWebsite,
                   ({BusinessWebsites.WaitsSql}) AS isWebsiteWaiting,
                   business.verification_status AS verificationStatus,
                   business.publication_status AS publicationStatus, business.management_status AS managementStatus,
                   business.operational_status AS operationalStatus,
                   business.operational_reason_code AS operationalReasonCode, business.reopens_on AS reopensOn,
                   business.pending_display_name AS pendingDisplayName,
                   business.pending_display_name_kn AS pendingDisplayNameKn,
                   business.name_review_since AS nameReviewSince,
                   (SELECT count(*) FROM provider.branches branch
                    WHERE branch.business_id = business.id AND branch.archived_at IS NULL)::int AS branchCount,
                   (SELECT count(*) FROM provider.branches branch
                    WHERE branch.business_id = business.id AND branch.archived_at IS NULL
                      AND branch.status = @published)::int AS publishedBranchCount,
                   business.version
            FROM provider.businesses business
            WHERE business.id = @businessId AND business.archived_at IS NULL
            """ + (transaction is null ? "" : " FOR NO KEY UPDATE OF business"),
            new { businessId, published = BranchStatuses.Published }, transaction,
            cancellationToken: ct));

    /// <summary>
    /// A draft nobody verified yet: private, so a PATCH stores every field at once, unaudited, whoever may edit it.
    /// Unlike ProviderScope's creator rule, ownership doesn't matter here: no customer sees the draft either way. Any
    /// other business, verified, revoked or listed, is reviewed (DEC-055) and audited (architect hook review of
    /// c5ce6afc and 267e00ac).
    /// </summary>
    public bool IsPrivateDraft => PublicationStatus == BusinessPublicationStatuses.Draft
                               && !ProviderScope.CreatorEndingVerifications.Contains(VerificationStatus);

    /// <summary>The row as <see cref="ProviderScope"/> checks it.</summary>
    public ScopedBusiness ToScoped() => new(Id, CreatedBy, VerificationStatus, PublicationStatus, ManagementStatus,
        OperationalStatus, Version, ManagementChangedAt: null);

    public BusinessFields Fields() => new(DisplayName, DisplayNameKn, LegalName, PrimaryCategoryId, CategoryIds,
        Description, Website);

    /// <summary>The names waiting for staff review (DEC-055), or null.</summary>
    public BusinessNames? Waiting() =>
        PendingDisplayName is { } pending ? new BusinessNames(pending, PendingDisplayNameKn) : null;

    /// <summary>
    /// The answer for a caller with <paramref name="roles"/>; the legal name, the waiting rename and the permission
    /// only for one who may edit (security review ST-053 S-12, S-14, S-19), as <paramref name="claimDraft"/> was read
    /// only for them. Anyone else gets the website customers get, not that another one is asked for (ST-121 design §5).
    /// </summary>
    public ProviderBusinessDto ToDto(IReadOnlyList<string> roles, bool canEdit, ClaimDraftDto? claimDraft) => new(
        Id, DisplayName, DisplayNameKn, canEdit ? LegalName : null, PrimaryCategoryId, CategoryIds, Description,
        canEdit ? Website : ApprovedWebsite, VerificationStatus, PublicationStatus, ManagementStatus,
        OperationalStatus, OperationalReasonCode, ReopensOn, BranchCount, PublishedBranchCount, roles,
        canEdit ? [ProviderPermissions.BusinessProfileEdit] : [],
        // ck_business_name_review_together sets the time whenever a name waits.
        canEdit && Waiting() is { } waiting
            ? new PendingNameDto(waiting.DisplayName, waiting.DisplayNameKn,
                new DateTimeOffset(DateTime.SpecifyKind(NameReviewSince.GetValueOrDefault(), DateTimeKind.Utc)))
            : null,
        canEdit && IsWebsiteWaiting ? new WebsiteReviewDto(ApprovedWebsite) : null, claimDraft, Version);
}
