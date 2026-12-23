using System.Data.Common;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>
/// API-90.14, API-90.15's body: a reason code from the action's list, and a note only staff read.
/// </summary>
public sealed record EnforcementRequest(string? ReasonCode, string? Note);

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

    /// <summary>To suspend a business or a branch, or to lock a person.</summary>
    public static readonly IReadOnlySet<string> SuspendReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        "FRAUD", "IMPERSONATION", "PROHIBITED", "UNLAWFUL_CONTENT", "SAFETY", "ACCOUNT_COMPROMISED", "OTHER"
    };

    /// <summary>To lift either.</summary>
    public static readonly IReadOnlySet<string> ReinstateReasons =
        new HashSet<string>(StringComparer.Ordinal) { "RESOLVED", "MISTAKE", "OTHER" };

    /// <summary>The request's first problem, or null. The note is required: it is why, for the next admin.</summary>
    public static Error? ProblemOf(EnforcementRequest request, IReadOnlySet<string> reasons)
    {
        if (request.ReasonCode is null || !reasons.Contains(request.ReasonCode))
            return Invalid("reasonCode", InvalidCode,
                $"reasonCode must be one of {string.Join(", ", reasons.Order(StringComparer.Ordinal))}.");
        return (request.Note?.Trim().Length ?? 0) switch
        {
            < MinimumNoteLength => Invalid("note", TooShortCode,
                $"note must say why, in at least {MinimumNoteLength} characters."),
            > MaximumNoteLength => Invalid("note", TooLongCode,
                $"note must be at most {MaximumNoteLength} characters."),
            _ => null
        };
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
