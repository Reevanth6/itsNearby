using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>provider.verification_cases values (03 §3.2) and the staff queue's rules (ST-052 design §3).</summary>
public static class CaseStatuses
{
    public const string Open = "OPEN";
    public const string Assigned = "ASSIGNED";
    public const string WaitingOnClaimant = "WAITING_ON_CLAIMANT";
    public const string Decided = "DECIDED";
    public const string Closed = "CLOSED";

    /// <summary>Cases still needing someone: the queue's default.</summary>
    public static readonly IReadOnlyList<string> Waiting = [Open, Assigned];

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>([Open, Assigned, WaitingOnClaimant, Decided, Closed]);
}

public static class CaseQueues
{
    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(["STANDARD", "CONFLICT", "HIGH_RISK", "APPEAL", "REVERIFICATION"]);
}

/// <summary>Where a case stands against its due date (AD-01).</summary>
public static class SlaStates
{
    public const string OnTrack = "ON_TRACK";
    public const string DueSoon = "DUE_SOON";
    public const string Breached = "BREACHED";

    /// <summary>DUE_SOON is the last day before the due date (design §3).</summary>
    public static string Of(DateTimeOffset dueAt, DateTimeOffset now) =>
        now >= dueAt ? Breached : now >= dueAt.AddDays(-1) ? DueSoon : OnTrack;
}

/// <summary>The staff queue's errors (design §2). A staff member never learns more than a 403 says.</summary>
public static class VerificationErrors
{
    public const string ConflictOfInterestCode = "conflict_of_interest";
    public const string AssigneeNotStaffCode = "assignee_not_staff";
    public const string EvidencePurgedCode = "evidence_purged";
    public const string CaseAssignedToOtherCode = "case_assigned_to_other";

    /// <summary>OPS-01: staff can't open or decide a case they are part of.</summary>
    public static readonly Error ConflictOfInterest = new(ConflictOfInterestCode,
        "You are part of this case, so another staff member must handle it.", StatusCodes.Status403Forbidden);

    public static readonly Error AssigneeNotStaff = new(AssigneeNotStaffCode,
        "Cases can only be assigned to a moderator or platform admin.", StatusCodes.Status422UnprocessableEntity);

    /// <summary>Design §8: another staff member holds the case; reassigning it takes <c>reassign: true</c>.</summary>
    public static readonly Error CaseAssignedToOther = new(CaseAssignedToOtherCode,
        "Another staff member has this case.", StatusCodes.Status409Conflict);

    public static readonly Error CaseNotFound = new(ErrorCodes.NotFound, "No such case.",
        StatusCodes.Status404NotFound);

    public static readonly Error EvidenceNotFound = new(ErrorCodes.NotFound, "No such evidence on this case.",
        StatusCodes.Status404NotFound);

    /// <summary>The retention job removed it (ST-050 slice 3, architect review A-5).</summary>
    public static readonly Error EvidencePurged = new(EvidencePurgedCode,
        "This evidence was deleted under the retention rules.", StatusCodes.Status410Gone);

    /// <summary>Security S-3: evidence views per staff member per hour.</summary>
    public static readonly Error TooManyViews = new(ErrorCodes.RateLimited,
        "You have opened a lot of evidence in the last hour. Try again later.",
        StatusCodes.Status429TooManyRequests);

    public static readonly Error ViewExpired = new(ErrorCodes.NotFound,
        "This view has expired or was used. Open the evidence again.", StatusCodes.Status404NotFound);

    public static Error Validation(string message) => ProviderErrors.Validation(message);
}

/// <summary>The query of API-90.1.</summary>
public sealed record CaseQuery(string? Queue, string? Status, string? Assignee, string? Cursor, int? Limit);

/// <summary>One case in the queue (API-90.1). No claimant phone or name (UX-AD-05).</summary>
public sealed record CaseSummaryDto(Guid CaseId, Guid ClaimId, string Queue, string Status, int Priority,
    DateTimeOffset SlaDueAt, string SlaState, string BusinessName, string ClaimType, DateTimeOffset SubmittedAt,
    CaseAssigneeDto? Assignee, int EvidenceCount, bool HasConflict);

public sealed record CaseAssigneeDto(Guid Id, bool IsMe);

/// <summary>AD-01: open cases per queue and per SLA state.</summary>
public sealed record QueueSummaryDto(IReadOnlyList<QueueCountDto> Queues);

public sealed record QueueCountDto(string Queue, int OnTrack, int DueSoon, int Breached, int Unassigned);

/// <summary>API-90.3. Null assignee means the caller.</summary>
/// <summary>API-90.3. <c>Reassign</c> moves a case someone else holds (design §8); without it that is 409.</summary>
public sealed record AssignCaseRequest(Guid? AssigneeId, bool Reassign = false);

/// <summary>Who a staff call is from: the user and their session (the session binds an evidence view).</summary>
public sealed record StaffCaller(Guid UserId, Guid SessionId);
