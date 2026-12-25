using Dapper;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A business as the permission check needs it: who created it, whether it was ever published, whether it is verified,
/// whether anyone manages it (security review ST-060 S-13, S-14), and its operational status and version (ST-053
/// slice a2: API-40.12 and API-40.15).
/// </summary>
public sealed record ScopedBusiness(Guid Id, Guid? CreatedBy, string VerificationStatus, string PublicationStatus,
    string ManagementStatus, string OperationalStatus, int Version, DateTime? ManagementChangedAt)
{
    /// <summary>J04: staff suspended the business; only they lift it (SM-03).</summary>
    public bool IsSuspended => OperationalStatus == OperationalStatuses.Suspended;

    /// <summary>The one rule for a write to a branch: its business or the branch itself is suspended (J04).</summary>
    public bool SuspendsWritesTo(BranchRow branch) => IsSuspended || branch.Status == BranchStatuses.Suspended;
}

/// <summary>The <c>businesses.publication_status</c> value the creator rule reads (03 §3.2).</summary>
public static class BusinessPublicationStatuses
{
    public const string Draft = "DRAFT";
}

/// <summary>
/// How a write holds the business while it works: <see cref="ForUpdate"/> to count its branches; <see cref="ForShare"/>
/// (<c>FOR SHARE</c>) so its verification and owner can't change underneath, since a claim decision's
/// <c>UPDATE</c> waits for it, while patches to sibling branches still run side by side (architect review ST-051
/// §11, CS-47). <c>FOR KEY SHARE</c> would not do: an <c>UPDATE</c> of non-key columns doesn't wait for it.
/// </summary>
public enum BusinessLock
{
    None,
    ForShare,
    ForUpdate
}

/// <summary>
/// One check: may the caller do this to the business, or to one of its branches. <paramref name="BranchStatus"/> is
/// the branch's status when the check is about one (the creator rule's defence in depth, ST-060 A-19).
/// </summary>
public sealed record ScopeCheck(Guid Caller, ScopedBusiness Business, Guid? BranchId, string Permission,
    string? BranchStatus = null);

/// <summary>
/// The branches of a business a caller may list (API-40.6b): <see cref="IsAll"/>, or only <see cref="BranchIds"/>;
/// neither is <see cref="None"/>.
/// </summary>
public sealed record BranchVisibility(bool IsAll, IReadOnlyList<Guid> BranchIds)
{
    public static readonly BranchVisibility All = new(true, []);
    public static readonly BranchVisibility None = new(false, []);

    public bool IsNone => !IsAll && BranchIds.Count == 0;
}

/// <summary>What the check found: whether the caller may act, and whether only as a draft's creator.</summary>
public sealed record ScopeAnswer(bool IsAllowed, bool IsDraftCreator)
{
    public static readonly ScopeAnswer Refused = new(false, false);
}

/// <summary>
/// Who may read a business (API-40.4 GET, ST-053 design §17.2): the caller's ACTIVE roles on it, or none when the
/// caller reads it only as the creator of an open draft nobody owns.
/// </summary>
public sealed record BusinessReader(IReadOnlyList<ProviderRole> Roles, bool IsDraftCreator);

/// <summary>
/// The 03 §4.5 permission check (ST-051 design §3, §13; security review ST-051 S-5; ST-060 design §10). OWNER holds
/// every permission on the business and its branches; BRANCH_MANAGER holds <c>branch.profile.edit</c>,
/// <c>branch.hours.edit</c>, <c>branch.status.set</c> (ST-053 security S-1) and the two catalog permissions on its own
/// branch; CATALOG_EDITOR only the catalog ones on its branch (ST-060 S-2;
/// <c>permissions[]</c> overrides wait for ST-102). A draft's creator holds every permission only while the business
/// has never been published, isn't VERIFIED or REVOKED, and nobody owns it (API-40.6, ST-060 S-13): once a claim is
/// approved, or the business was ever public, the creator's access ends for good; and never on a PUBLISHED branch
/// (defence in depth, A-19). Roles are read on the caller's connection and transaction, after the row is locked, so a
/// role revoked a moment earlier counts. Anything not allowed is the caller's 404 (API-04.2).
/// </summary>
public sealed class ProviderScope(IProviderRoles roles)
{
    /// <summary>
    /// The verifications that end the creator's rule for good (S-13); also <see cref="ClaimantDeletion"/>'s "a
    /// draft" (security code review C-4).
    /// </summary>
    internal static readonly string[] CreatorEndingVerifications =
        [VerificationStatuses.Verified, VerificationStatuses.Revoked];

    public async Task<bool> AllowsAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        ScopeCheck check, CancellationToken ct) => (await CheckAsync(connection, transaction, check, ct)).IsAllowed;

    /// <summary>The check, saying also whether the caller is allowed only as the draft's creator.</summary>
    public async Task<ScopeAnswer> CheckAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        ScopeCheck check, CancellationToken ct)
    {
        var held = await roles.RolesOnAsync(connection, transaction, check.Caller, check.Business.Id, ct);
        if (held.Any(role => Grants(role, check))) return new ScopeAnswer(true, false);
        var isCreator = IsCreatorOfOpenDraft(check)
                        && !await roles.HasOwnerAsync(connection, transaction, check.Business.Id, ct);
        return isCreator ? new ScopeAnswer(true, true) : ScopeAnswer.Refused;
    }

    /// <summary>
    /// API-40.4 GET (ST-053 design §17.2, architect §18 F1): any ACTIVE role on the business, or the creator rule
    /// above; null for anyone else, the caller's 404.
    /// </summary>
    public async Task<BusinessReader?> ReaderOfAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid caller, ScopedBusiness business, CancellationToken ct)
    {
        var held = await roles.RolesOnAsync(connection, transaction, caller, business.Id, ct);
        if (held.Count > 0) return new BusinessReader(held, false);
        return IsCreatorOfOpenDraft(new ScopeCheck(caller, business, null, ProviderPermissions.BusinessProfileEdit))
               && !await roles.HasOwnerAsync(connection, transaction, business.Id, ct)
            ? new BusinessReader([], true)
            : null;
    }

    /// <summary>
    /// API-40.6b (ST-053 design §14, security review ST-053 S-1): the branches of the business the caller may list.
    /// An OWNER, or the creator of an open draft nobody owns, sees them all; a BRANCH_MANAGER or CATALOG_EDITOR only
    /// the branches its roles name; anyone else none, the caller's 404. A creator's draft was never published, and
    /// publishing a branch publishes its business, so the creator's list holds no PUBLISHED branch (A-19).
    /// </summary>
    public async Task<BranchVisibility> VisibleBranchesAsync(NpgsqlConnection connection, Guid caller,
        ScopedBusiness business, CancellationToken ct)
    {
        var held = await roles.RolesOnAsync(connection, null, caller, business.Id, ct);
        if (held.Any(role => role.Role == ProviderRoleNames.Owner)) return BranchVisibility.All;
        if (IsCreatorOfOpenDraft(new ScopeCheck(caller, business, null, ProviderPermissions.BranchProfileEdit))
            && !await roles.HasOwnerAsync(connection, null, business.Id, ct))
            return BranchVisibility.All;
        var ownBranchIds = held.Where(role => BranchRoles.Contains(role.Role)).Select(role => role.BranchId)
            .OfType<Guid>().Distinct().ToList();
        return ownBranchIds.Count == 0 ? BranchVisibility.None : new BranchVisibility(false, ownBranchIds);
    }

    // S-13: the one condition for "a draft", for branch and catalog permissions alike.
    private static bool IsCreatorOfOpenDraft(ScopeCheck check) =>
        check.Business.CreatedBy == check.Caller
        && check.Business.PublicationStatus == BusinessPublicationStatuses.Draft
        && !CreatorEndingVerifications.Contains(check.Business.VerificationStatus)
        && check.BranchStatus != BranchStatuses.Published;

    /// <summary>
    /// Security review ST-051 S-7, design §14: whether the caller is in a branch-location flow somewhere, as an OWNER
    /// or BRANCH_MANAGER of any business, or as the creator of an open draft nobody owns yet (the creator rule above,
    /// security review ST-060 C-4: never published, neither VERIFIED nor REVOKED). The
    /// drafts read are bounded like the creator's own list (API-40.1, <see cref="BusinessDraftService.MaximumDrafts"/>,
    /// newest first), and Identity answers for all of them in one query.
    /// </summary>
    public async Task<bool> MayLocateBranchesAsync(NpgsqlConnection connection, Guid caller, CancellationToken ct) =>
        await roles.HoldsLocationRoleAsync(connection, caller, ct)
        || await CreatedOpenDraftAsync(connection, null, caller, ct);

    /// <summary>
    /// Whether the caller created an open draft nobody owns yet: the creator rule above, for their newest drafts
    /// (<see cref="BusinessDraftService.MaximumDrafts"/>), with Identity answering for all of them in one query; both
    /// reads in the caller's transaction when it has one.
    /// </summary>
    public async Task<bool> CreatedOpenDraftAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid caller, CancellationToken ct)
    {
        var drafts = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM provider.businesses
            WHERE created_by = @caller AND archived_at IS NULL AND publication_status = @draft
              AND verification_status <> ALL(@ending)
            ORDER BY id DESC
            LIMIT @limit
            """, new
        {
            caller, draft = BusinessPublicationStatuses.Draft, ending = CreatorEndingVerifications,
            limit = BusinessDraftService.MaximumDrafts
        },
            transaction, cancellationToken: ct))).ToList();
        return drafts.Count > 0 && await roles.AnyWithoutOwnerAsync(connection, transaction, drafts, ct);
    }

    /// <summary>
    /// The business's row for the check, or null when there is none (or it is archived), locked as asked. Lock order
    /// (architect review ST-051 §11, CS-45): the business before any of its branches, in every write.
    /// </summary>
    public static Task<ScopedBusiness?> BusinessAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid businessId, BusinessLock businessLock, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ScopedBusiness>(new CommandDefinition(
            """
            SELECT id, created_by AS createdBy, verification_status AS verificationStatus,
                   publication_status AS publicationStatus, management_status AS managementStatus,
                   operational_status AS operationalStatus, version,
                   management_changed_at AS managementChangedAt
            FROM provider.businesses WHERE id = @businessId AND archived_at IS NULL
            """ + LockClauseOf(businessLock), new { businessId }, transaction, cancellationToken: ct));

    /// <summary>
    /// The business of a branch, found from the branch row in the same statement and locked as asked (a branch never
    /// changes business), or null when either is missing or the business is archived. What a write that knows only
    /// the branch takes first, before the branch itself (CS-45).
    /// </summary>
    public static Task<ScopedBusiness?> BusinessOfBranchAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid branchId, BusinessLock businessLock, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ScopedBusiness>(new CommandDefinition(
            """
            SELECT id, created_by AS createdBy, verification_status AS verificationStatus,
                   publication_status AS publicationStatus, management_status AS managementStatus,
                   operational_status AS operationalStatus, version,
                   management_changed_at AS managementChangedAt
            FROM provider.businesses
            WHERE id = (SELECT business_id FROM provider.branches WHERE id = @branchId) AND archived_at IS NULL
            """ + LockClauseOf(businessLock), new { branchId }, transaction, cancellationToken: ct));

    private static string LockClauseOf(BusinessLock businessLock) => businessLock switch
    {
        BusinessLock.ForUpdate => " FOR NO KEY UPDATE",
        BusinessLock.ForShare => " FOR SHARE",
        _ => ""
    };

    // The roles held on one branch (03 §2 ck_scope); an unknown role sees nothing.
    private static readonly string[] BranchRoles = [ProviderRoleNames.BranchManager, ProviderRoleNames.CatalogEditor];

    private static readonly string[] CatalogPermissions =
        [ProviderPermissions.CatalogOfferEdit, ProviderPermissions.CatalogStockConfirm];

    // ST-053 security S-1: each branch permission by its name, never a "branch." prefix, which would also hand out
    // branch.staff.manage once it exists. CATALOG_EDITOR gets neither new one until delegation (API-40.16) exists.
    private static readonly string[] BranchManagerPermissions =
    [
        ProviderPermissions.BranchProfileEdit, ProviderPermissions.BranchHoursEdit,
        ProviderPermissions.BranchStatusSet, .. CatalogPermissions
    ];

    // A branch role grants only on its own branch; the roles were read for this business, so a role row naming a
    // branch of another business never matches (S-1).
    private static bool Grants(ProviderRole role, ScopeCheck check) => role.Role switch
    {
        ProviderRoleNames.Owner => true,
        ProviderRoleNames.BranchManager =>
            BranchManagerPermissions.Contains(check.Permission) && IsOwnBranch(role, check),
        ProviderRoleNames.CatalogEditor => CatalogPermissions.Contains(check.Permission) && IsOwnBranch(role, check),
        _ => false
    };

    private static bool IsOwnBranch(ProviderRole role, ScopeCheck check) =>
        check.BranchId is { } branchId && role.BranchId == branchId;
}
