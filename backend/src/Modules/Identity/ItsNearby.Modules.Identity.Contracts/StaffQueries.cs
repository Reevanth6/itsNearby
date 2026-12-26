using System.Data.Common;

namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>A user as staff may see them in a case (UX-AD-05): the phone masked, never whole.</summary>
public sealed record StaffUserSummary(Guid Id, string MaskedPhone, string Status, DateTimeOffset CreatedAt)
{
    /// <summary>The account can sign in and be given a role; not locked, closed or deleted.</summary>
    public bool IsActive => Status == AccountStatuses.Active;
}

/// <summary>The account statuses more than one module reads (03 §3.1 <c>users.status</c>).</summary>
public static class AccountStatuses
{
    public const string Active = "ACTIVE";
}

/// <summary>
/// Identity's answers about roles and users for another module's staff screens (ARC-02.1, ARC-02.3; architect
/// review ST-052 A-3). Each reads on the caller's connection and transaction, so a caller holding a lock never waits
/// for a second pooled connection (CS-45), and each reads the live rows, so a revoked role counts at once (S-4).
/// </summary>
public interface IStaffQueries
{
    /// <summary>Whether the user holds one of <paramref name="roles"/> as an ACTIVE platform role.</summary>
    Task<bool> HoldsRoleAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        IReadOnlyCollection<string> roles, CancellationToken ct);

    /// <summary>Whether the user holds any ACTIVE role on the business (OPS-01: no staff decide their own).</summary>
    Task<bool> HoldsBusinessRoleAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct);

    /// <summary>
    /// Whether the user holds or ever held a role on the business (ST-081, J10): an admin whose role there ended
    /// yesterday has the same stake in it today.
    /// </summary>
    Task<bool> HasHeldBusinessRoleAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct);

    /// <summary>Every business on which the user holds or ever held a role (ST-071: a list leaves them out).</summary>
    Task<IReadOnlyList<Guid>> BusinessesEverHeldAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        CancellationToken ct);

    /// <summary>The users that exist, masked; a missing id is left out.</summary>
    Task<IReadOnlyList<StaffUserSummary>> SummariesAsync(DbConnection connection, DbTransaction? transaction,
        IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}
