using System.Data.Common;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>
/// API-90.14, API-90.15's body: a reason code from the action's list, and a note only staff read. <c>Proofs</c> comes
/// with <see cref="EnforcementRules.OwnerConfirmed"/> alone: what showed whose the account is, as codes.
/// </summary>
public sealed record EnforcementRequest(string? ReasonCode, string? Note, IReadOnlyList<string>? Proofs = null);

/// <summary>An admin acting through a request: who, on which session, with which step-up token.</summary>
public sealed record EnforcingAdmin(Guid UserId, Guid SessionId, string? StepUpToken);

/// <summary>The staff reason codes (ST-081 design §4, §5), and the check of a request.</summary>
public static class EnforcementRules
{
    public const int MinimumNoteLength = 10;
    public const int MaximumNoteLength = 1000;

    // 03 §4.2's field codes, as every other form's.
    private const string InvalidCode = "invalid";
    private const string TooShortCode = "too_short";
    private const string TooLongCode = "too_long";

    /// <summary>Someone else is using the account: only its owner's proofs, or a mistaken lock, open it.</summary>
    public const string AccountCompromised = "ACCOUNT_COMPROMISED";

    /// <summary>The account is back with its owner, who showed it with <see cref="MinimumProofs"/> proofs.</summary>
    public const string OwnerConfirmed = "OWNER_CONFIRMED";

    public const string Mistake = "MISTAKE";
    public const int MinimumProofs = 2;

    /// <summary>
    /// What shows whose an account is (DEC-109). Never a code or a call to its number: after a SIM swap a thief passes
    /// both. The phone company's written word, a contact known before the lock, the papers of an approved claim.
    /// </summary>
    public static readonly IReadOnlySet<string> OwnershipProofs = new HashSet<string>(StringComparer.Ordinal)
    {
        "OPERATOR_CONFIRMED", "KNOWN_CONTACT", "CLAIM_EVIDENCE"
    };

    /// <summary>To suspend a business or a branch, or to lock a person.</summary>
    public static readonly IReadOnlySet<string> SuspendReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        "FRAUD", "IMPERSONATION", "PROHIBITED", "UNLAWFUL_CONTENT", "SAFETY", AccountCompromised, "OTHER"
    };

    /// <summary>To lift a suspension.</summary>
    public static readonly IReadOnlySet<string> ReinstateReasons =
        new HashSet<string>(StringComparer.Ordinal) { "RESOLVED", Mistake, "OTHER" };

    /// <summary>
    /// To unlock a person. An owner may be confirmed whatever the lock was for; <see cref="Opens"/> says when they must.
    /// </summary>
    public static readonly IReadOnlySet<string> UnlockReasons =
        new HashSet<string>(ReinstateReasons, StringComparer.Ordinal) { OwnerConfirmed };

    /// <summary>Whether an account locked for <paramref name="lockReason"/> may be opened for this reason.</summary>
    public static bool Opens(string? lockReason, string? unlockReason) =>
        lockReason != AccountCompromised || unlockReason is OwnerConfirmed or Mistake;

    /// <summary>The request's first problem, or null. The note is required: it is why, for the next admin.</summary>
    public static Error? ProblemOf(EnforcementRequest request, IReadOnlySet<string> reasons)
    {
        if (request.ReasonCode is null || !reasons.Contains(request.ReasonCode))
            return Invalid("reasonCode", InvalidCode,
                $"reasonCode must be one of {string.Join(", ", reasons.Order(StringComparer.Ordinal))}.");
        if (ProofProblemOf(request) is { } proofProblem) return proofProblem;
        return (request.Note?.Trim().Length ?? 0) switch
        {
            < MinimumNoteLength => Invalid("note", TooShortCode,
                $"note must say why, in at least {MinimumNoteLength} characters."),
            > MaximumNoteLength => Invalid("note", TooLongCode,
                $"note must be at most {MaximumNoteLength} characters."),
            _ => null
        };
    }

    /// <summary>Two different proofs we know, or none at all for any other reason.</summary>
    private static Error? ProofProblemOf(EnforcementRequest request)
    {
        var proofs = request.Proofs ?? [];
        if (request.ReasonCode != OwnerConfirmed)
            return proofs.Count == 0
                ? null
                : Invalid("proofs", InvalidCode, $"proofs go with {OwnerConfirmed} only.");
        return proofs.All(OwnershipProofs.Contains) && proofs.Distinct(StringComparer.Ordinal).Count() >= MinimumProofs
            ? null
            : Invalid("proofs", InvalidCode, $"proofs must hold at least {MinimumProofs} of "
                + $"{string.Join(", ", OwnershipProofs.Order(StringComparer.Ordinal))}.");
    }

    private static Error Invalid(string field, string code, string message) =>
        new(ErrorCodes.ValidationFailed, message, 400) { Errors = [new FieldError(field, code, message)] };
}

/// <summary>What stops an admin before the business or person is looked at.</summary>
public static class StaffEnforcementErrors
{
    public static readonly Error StepUpRequired = new(ErrorCodes.StepUpRequired,
        "Enter a new code from your authenticator app to confirm this.", 403);

    /// <summary>The role ended between the endpoint's check and the change.</summary>
    public static readonly Error NotAdmin = new(ErrorCodes.Forbidden, "Only a platform admin can do this.", 403);
}

/// <summary>
/// Whether this admin may suspend or lock now (ST-081 design §2, DEC-076), asked first in the change's own
/// transaction: still a PLATFORM_ADMIN, then the authenticator's grant spent. A refusal the change makes later rolls
/// back, so the grant is left unspent.
/// </summary>
public interface IStaffEnforcement
{
    /// <summary>Null when both hold; else what to answer.</summary>
    Task<Error?> RefusalAsync(DbConnection connection, DbTransaction transaction, EnforcingAdmin admin,
        CancellationToken ct);
}
