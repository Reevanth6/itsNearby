using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>API-90.14's body: a reason code from the action's list, and a note only staff read.</summary>
public sealed record EnforcementRequest(string? ReasonCode, string? Note);

/// <summary>The business or branch as it now is; the version is what the next reinstate sends as If-Match.</summary>
public sealed record EnforcementDto(Guid Id, string Status, int Version);

/// <summary>An admin acting through a request: who, on which session, with which step-up token.</summary>
public sealed record EnforcingAdmin(Guid UserId, Guid SessionId, string? StepUpToken);

/// <summary>
/// One change by an admin: the business or branch it is about, and the version read, for a reinstate alone.
/// </summary>
public sealed record EnforcementCommand(EnforcingAdmin Admin, Guid TargetId, EnforcementRequest Request, int? Version);

/// <summary>The staff reason codes (ST-081 design §4), and the check of a request.</summary>
public static class EnforcementRules
{
    public const int MinimumNoteLength = 10;
    public const int MaximumNoteLength = 1000;

    public static readonly IReadOnlySet<string> SuspendReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        "FRAUD", "IMPERSONATION", "PROHIBITED", "UNLAWFUL_CONTENT", "SAFETY", "ACCOUNT_COMPROMISED", "OTHER"
    };

    public static readonly IReadOnlySet<string> ReinstateReasons =
        new HashSet<string>(StringComparer.Ordinal) { "RESOLVED", "MISTAKE", "OTHER" };

    /// <summary>The request's first problem, or null. The note is required: it is why, for the next admin.</summary>
    public static Error? ProblemOf(EnforcementRequest request, IReadOnlySet<string> reasons)
    {
        if (request.ReasonCode is null || !reasons.Contains(request.ReasonCode))
            return ProviderErrors.FieldValidation("reasonCode", ProviderFieldCodes.Invalid,
                $"reasonCode must be one of {string.Join(", ", reasons.Order(StringComparer.Ordinal))}.");
        return (request.Note?.Trim().Length ?? 0) switch
        {
            < MinimumNoteLength => ProviderErrors.FieldValidation("note", ProviderFieldCodes.TooShort,
                $"note must say why, in at least {MinimumNoteLength} characters."),
            > MaximumNoteLength => ProviderErrors.FieldValidation("note", ProviderFieldCodes.TooLong,
                $"note must be at most {MaximumNoteLength} characters."),
            _ => null
        };
    }
}

/// <summary>What events and customers' caches are told: never the staff's code (D-5, D-12).</summary>
public static class EnforcementEventReasons
{
    public const string Suspended = "STAFF_SUSPENDED";
    public const string Reinstated = "STAFF_REINSTATED";
}

/// <summary>API-90.14's refusals. Each says what the admin can do next.</summary>
public static class EnforcementErrors
{
    public static readonly Error StepUpRequired = new(ErrorCodes.StepUpRequired,
        "Enter a new code from your authenticator app to confirm this.", StatusCodes.Status403Forbidden);

    /// <summary>The role ended between the endpoint's check and the change.</summary>
    public static readonly Error NotAdmin = new(ErrorCodes.Forbidden, "Only a platform admin can do this.",
        StatusCodes.Status403Forbidden);

    public static readonly Error ConflictOfInterest = new(VerificationErrors.ConflictOfInterestCode,
        "You hold a role on this business, created it or claimed it, so another admin must do this.",
        StatusCodes.Status403Forbidden);

    public static readonly Error BusinessNotFound = new(ErrorCodes.NotFound, "No such business.",
        StatusCodes.Status404NotFound);

    public static readonly Error PreconditionRequired = new(ErrorCodes.PreconditionRequired,
        "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired);

    public static readonly Error Archived = Refused("It is archived, so it isn't shown to anyone.");
    public static readonly Error AlreadySuspended = Refused("It is already suspended.");
    public static readonly Error NotSuspended = Refused("It isn't suspended.");

    public static readonly Error BranchNotPublished =
        Refused("Only a published branch can be suspended. Suspend the business instead.");

    private static Error Refused(string message) =>
        new(ErrorCodes.InvalidStateTransition, message, StatusCodes.Status422UnprocessableEntity);
}
