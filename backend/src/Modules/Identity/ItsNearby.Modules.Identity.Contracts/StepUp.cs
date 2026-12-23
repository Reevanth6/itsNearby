using System.Data.Common;

namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>
/// What a step-up grant unlocks (01 §1.3, ID-04.3, 03 API-10.10/90.14/90.15). A grant works for one purpose only,
/// so a code confirmed for a data export can't delete the account.
/// V1 purposes only (D001); V2 adds its own (account closure, billing) when it ships. Provisional list.
/// </summary>
public static class StepUpPurposes
{
    public const string AccountDeletion = "ACCOUNT_DELETION";
    public const string DataExport = "DATA_EXPORT";
    public const string OwnershipTransfer = "OWNERSHIP_TRANSFER";
    public const string OwnerRemoval = "OWNER_REMOVAL";
    public const string OwnerGrant = "OWNER_GRANT";
    public const string AdminAction = "ADMIN_ACTION";

    /// <summary>
    /// Suspending a business or locking a person (ST-081 design §2, DEC-076): confirmed with the authenticator app
    /// alone, so it isn't in <see cref="All"/>, what a code by message may unlock.
    /// </summary>
    public const string StaffEnforcement = "STAFF_ENFORCEMENT";

    /// <summary>The purposes a code sent to the phone unlocks (API-10.6).</summary>
    public static readonly string[] All =
        [AccountDeletion, DataExport, OwnershipTransfer, OwnerRemoval, OwnerGrant, AdminAction];
}

/// <summary>
/// Spends a step-up grant (ARC-02.1: other modules use Identity only through this contract). A grant is used once,
/// for its own session and purpose, within its lifetime, and only while the session is still live and its user is
/// still active. Pass the
/// action's transaction so the grant, the action and its audit row commit together (ARC-05.1).
/// </summary>
public interface IStepUpGrants
{
    /// <summary>
    /// True once for a valid token; false for a missing, used, expired, foreign or logged-out one, or when the
    /// user is no longer active.
    /// </summary>
    /// <exception cref="InvalidOperationException">The transaction has no open connection (a caller bug).</exception>
    Task<bool> TryConsumeAsync(Guid sessionId, string purpose, string? stepUpToken, DbTransaction transaction,
        CancellationToken ct);
}
