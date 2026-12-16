using Dapper;
using ItsNearby.Modules.Identity.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>The 03 §4.5 permissions this module checks so far (ST-051).</summary>
public static class ProviderPermissions
{
    public const string BusinessProfileEdit = "business.profile.edit";
    public const string BranchProfileEdit = "branch.profile.edit";
}

/// <summary>A business as the permission check needs it: who created it, and whether it is verified.</summary>
public sealed record ScopedBusiness(Guid Id, Guid? CreatedBy, string VerificationStatus);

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

/// <summary>One check: may the caller do this to the business, or to one of its branches.</summary>
public sealed record ScopeCheck(Guid Caller, ScopedBusiness Business, Guid? BranchId, string Permission);

/// <summary>
/// The 03 §4.5 permission check (ST-051 design §3, §13; security review ST-051 S-5). OWNER holds every permission on
/// the business and its branches; BRANCH_MANAGER holds <c>branch.*</c> on its own branch. A draft's creator holds the
/// business and branch permissions while nobody owns the business and it isn't verified (API-40.6): once a claim is
/// approved and an OWNER exists, the creator's access ends. Roles are read on the caller's connection and
/// transaction, after the row is locked, so a role revoked a moment earlier counts. Anything not allowed is the
/// caller's 404 (API-04.2): the check says no, and the caller answers as for a missing row.
/// </summary>
public sealed class ProviderScope(IProviderRoles roles)
{
    public async Task<bool> AllowsAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        ScopeCheck check, CancellationToken ct)
    {
        var held = await roles.RolesOnAsync(connection, transaction, check.Caller, check.Business.Id, ct);
        if (held.Any(role => Grants(role, check))) return true;
        return check.Business.CreatedBy == check.Caller
            && check.Business.VerificationStatus != VerificationStatuses.Verified
            && !await roles.HasOwnerAsync(connection, transaction, check.Business.Id, ct);
    }

    /// <summary>
    /// Security review ST-051 S-7, design §14: whether the caller is in a branch-location flow somewhere, as an OWNER
    /// or BRANCH_MANAGER of any business, or as the creator of a draft nobody owns yet (the creator rule above). The
    /// drafts read are bounded like the creator's own list (API-40.1, <see cref="BusinessDraftService.MaximumDrafts"/>,
    /// newest first), and Identity answers for all of them in one query.
    /// </summary>
    public async Task<bool> MayLocateBranchesAsync(NpgsqlConnection connection, Guid caller, CancellationToken ct)
    {
        if (await roles.HoldsLocationRoleAsync(connection, caller, ct)) return true;
        var drafts = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM provider.businesses
            WHERE created_by = @caller AND archived_at IS NULL AND verification_status <> @verified
            ORDER BY id DESC
            LIMIT @limit
            """, new { caller, verified = VerificationStatuses.Verified, limit = BusinessDraftService.MaximumDrafts },
            cancellationToken: ct))).ToList();
        return drafts.Count > 0 && await roles.AnyWithoutOwnerAsync(connection, drafts, ct);
    }

    /// <summary>
    /// The business's row for the check, or null when there is none (or it is archived), locked as asked. Lock order
    /// (architect review ST-051 §11, CS-45): the business before any of its branches, in every write.
    /// </summary>
    public static Task<ScopedBusiness?> BusinessAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid businessId, BusinessLock businessLock, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ScopedBusiness>(new CommandDefinition(
            """
            SELECT id, created_by AS createdBy, verification_status AS verificationStatus
            FROM provider.businesses WHERE id = @businessId AND archived_at IS NULL
            """ + LockClauseOf(businessLock), new { businessId }, transaction, cancellationToken: ct));

    private static string LockClauseOf(BusinessLock businessLock) => businessLock switch
    {
        BusinessLock.ForUpdate => " FOR NO KEY UPDATE",
        BusinessLock.ForShare => " FOR SHARE",
        _ => ""
    };

    private static bool Grants(ProviderRole role, ScopeCheck check) => role.Role switch
    {
        ProviderRoleNames.Owner => true,
        ProviderRoleNames.BranchManager => check.Permission == ProviderPermissions.BranchProfileEdit
                                           && check.BranchId is { } branchId && role.BranchId == branchId,
        _ => false
    };
}
