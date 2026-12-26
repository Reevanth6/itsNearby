using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Support;

/// <summary>The query of <c>GET /v1/admin/grievances</c> (API-90.21).</summary>
public sealed record GrievanceQuery(string? Status, bool? SlaBreach, string? Cursor, int? Limit);

/// <summary>A ticket in the staff queue: no contact and no text (design §4, security S-8).</summary>
public sealed record GrievanceSummaryDto(
    Guid Id, string TicketNumber, string Category, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset AcknowledgeBy, DateTimeOffset ResolveBy, string? AcknowledgeSla, string ResolveSla,
    Guid? AssignedTo, int Version);

/// <summary>
/// A ticket for staff: its text as plain text, its contacts masked (unmasking is a separate, audited reveal), its
/// target as given (staff look it up; the complainant never learns whether it exists, S-10) and its history.
/// </summary>
public sealed record GrievanceDto(
    GrievanceSummaryDto Summary, string? TargetType, Guid? TargetId, string? Description, string? MaskedEmail,
    string? MaskedPhone, bool IsRaisedBySignedInUser, string? ReasonCode, string? OutcomeNote,
    Guid? LinkedModerationCaseId, bool IsPersonalDataRemoved, IReadOnlyList<GrievanceHistoryDto> History);

public sealed record GrievanceHistoryDto(string? FromStatus, string ToStatus, Guid? ActorUserId, DateTimeOffset At);

/// <summary>The body of <c>POST …/assign</c>: to the caller when no assignee is named.</summary>
public sealed record AssignGrievanceRequest(Guid? AssigneeId, bool Reassign = false);

/// <summary>The body of <c>POST …/decision</c> (design §4): the note is sent to the complainant (OPS-01.3).</summary>
public sealed record DecideGrievanceRequest(
    string? Outcome, string? ReasonCode, string? Note, Guid? LinkedModerationCaseId);

/// <summary>The body of <c>POST …/reveal-contact</c>: why the contact is needed (audited).</summary>
public sealed record RevealContactRequest(string? Reason);

/// <summary>The unmasked contacts, for one reveal.</summary>
public sealed record GrievanceContactDto(string? Email, string? Phone);

/// <summary>Where a ticket stands against its due time (as in the verification queue, design §10).</summary>
public static class GrievanceSla
{
    public const string OnTrack = "ON_TRACK";
    public const string DueSoon = "DUE_SOON";
    public const string Breached = "BREACHED";
    public const string Met = "MET";

    /// <summary>DUE_SOON is the last day before a resolve date; an acknowledgement is either due or late.</summary>
    public static string ResolveOf(DateTimeOffset resolveBy, DateTimeOffset? decidedAt, DateTimeOffset now) =>
        decidedAt is not null ? Met : now >= resolveBy ? Breached : now >= resolveBy.AddDays(-1) ? DueSoon : OnTrack;

    public static string? AcknowledgeOf(DateTimeOffset acknowledgeBy, DateTimeOffset? acknowledgedAt,
        DateTimeOffset now) =>
        acknowledgedAt is not null ? null : now >= acknowledgeBy ? Breached : OnTrack;
}

/// <summary>The reason codes a decision may give, by outcome (design §4).</summary>
internal static class GrievanceReasons
{
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ByOutcome =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [GrievanceValues.Resolved] = new HashSet<string>(StringComparer.Ordinal)
            {
                "CONTENT_REMOVED", "CONTENT_CORRECTED", "ACCOUNT_ACTION", "DATA_REQUEST_FULFILLED", "OTHER_RESOLVED"
            },
            [GrievanceValues.Rejected] = new HashSet<string>(StringComparer.Ordinal)
            {
                "NOT_A_VIOLATION", "INSUFFICIENT_INFORMATION", "DUPLICATE", "OUT_OF_SCOPE"
            }
        };
}

/// <summary>The staff queue's errors. A staff member never learns more than a 403 says.</summary>
internal static class StaffGrievanceErrors
{
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such grievance.", 404);

    public static readonly Error ConflictOfInterest = new("conflict_of_interest",
        "You are part of this grievance, so another staff member must handle it.", 403);

    public static readonly Error AdminOnly = new(ErrorCodes.Forbidden,
        "A grievance about a staff member's account or privacy is handled by a platform admin.", 403);

    public static readonly Error AssigneeNotStaff = new("assignee_not_staff",
        "Grievances can only be assigned to a moderator or platform admin.", 422);

    public static readonly Error AssignedToOther = new("grievance_assigned_to_other",
        "Another staff member has this grievance. Ask them, or have it reassigned.", 409);

    /// <summary>Only the staff member holding a ticket may unmask its contacts (DEC-048).</summary>
    public static readonly Error NotHeldByCaller = new("grievance_not_held",
        "Take the grievance before revealing its contacts.", 409);

    public static readonly Error InvalidTransition = new(ErrorCodes.InvalidStateTransition,
        "The grievance is not in a state that allows this.", 409);

    public static readonly Error VersionConflict = new(ErrorCodes.VersionConflict,
        "The grievance changed since you read it. Reload it and try again.", 412);

    public static readonly Error PreconditionRequired = new(ErrorCodes.PreconditionRequired,
        "Send If-Match with the grievance version you read.", StatusCodes.Status428PreconditionRequired);

    /// <summary>DEC-048: a grievance links only to a report case that exists (ST-071).</summary>
    public static readonly Error LinkedCaseUnknown = Invalid("linkedModerationCaseId names no report.");

    public static readonly Error PersonalDataRemoved = new("personal_data_removed",
        "This grievance's personal data was removed under the retention rules.", 410);

    public static readonly Error TooManyReveals = new(ErrorCodes.RateLimited,
        "You have revealed a lot of contacts in the last hour. Try again later.", 429);

    public static Error Invalid(string message) => new(ErrorCodes.ValidationFailed, message, 400);
}
