using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>The business or branch as it now is; the version is what the next reinstate sends as If-Match.</summary>
public sealed record EnforcementDto(Guid Id, string Status, int Version);

/// <summary>
/// One change by an admin: the business or branch it is about, and the version read, for a reinstate alone.
/// </summary>
public sealed record EnforcementCommand(EnforcingAdmin Admin, Guid TargetId, EnforcementRequest Request, int? Version);

/// <summary>What events and customers' caches are told: never the staff's code (D-5, D-12).</summary>
public static class EnforcementEventReasons
{
    public const string Suspended = "STAFF_SUSPENDED";
    public const string Reinstated = "STAFF_REINSTATED";
}

/// <summary>API-90.14's refusals. Each says what the admin can do next.</summary>
public static class EnforcementErrors
{
    public static readonly Error ConflictOfInterest = new(VerificationErrors.ConflictOfInterestCode,
        "You hold or held a role on this business, created it or claimed it, so another admin must do this.",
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
