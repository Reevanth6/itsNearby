using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Trust;

/// <summary>The body of <c>POST /v1/reports</c> (API-70.7): an item when <see cref="OfferId"/> is given.</summary>
public sealed record ReportRequest(Guid? BranchId, Guid? OfferId, string? Reason, string? Details);

/// <summary>
/// 202 to a report. <see cref="IsShopAsked"/> follows from the reason and the shop, never from earlier reports (design
/// §4).
/// </summary>
public sealed record ReportReceipt(bool IsShopAsked);

/// <summary>The item a report is about, by the title it had when it was reported.</summary>
public sealed record ReportedOffer(Guid Id, string Title);

/// <summary>
/// What a shop learns of a report (RPT-01.2, design §3): never the text or who, and the day but not the hour.
/// </summary>
public sealed record ShopReportDto(
    Guid Id, Guid BranchId, ReportedOffer? Offer, string Reason, int People, DateOnly LastReportedOn,
    DateTimeOffset AnswerBy, string? CurrentPhone, int Version);

/// <summary>The answer of <c>GET /v1/provider/reports</c> (API-70.9).</summary>
public sealed record ShopReportList(IReadOnlyList<ShopReportDto> Items);

/// <summary>The body of <c>POST /v1/provider/reports/{id}/response</c> (API-70.10).</summary>
public sealed record ShopAnswerRequest(string? Answer);

/// <summary>The query of <c>GET /v1/admin/reports</c> (API-90.8).</summary>
public sealed record ReportQuery(string? View, string? Cursor, int? Limit);

/// <summary>
/// A case in the staff's list. <see cref="Why"/> says why it is theirs, and is null while it is with the shop.
/// <see cref="LocalityName"/> is the one customers see, and null while they can't see the shop.
/// </summary>
public sealed record ReportSummaryDto(
    Guid Id, string BusinessName, string? LocalityName, ReportedOffer? Offer, string Reason, int People, string? Why,
    DateTimeOffset StaffFrom, DateTimeOffset DueAt, bool IsOverdue, string? Outcome, DateTimeOffset? ClosedAt,
    int Version);

/// <summary>The answer of <c>GET /v1/admin/reports/counts</c>: the staff's now, and those with their shops.</summary>
public sealed record ReportCountsDto(int Staff, int Shop);

/// <summary>What customers see of the shop now; null when it isn't public.</summary>
public sealed record ReportedShopNow(
    string Name, string LocationType, string? LocalityName, string? Address, string? Phone, string OperationalStatus);

/// <summary>One person's words; null when they gave none, or when they are no longer kept.</summary>
public sealed record ReportTextDto(DateTimeOffset At, string? Details);

public sealed record ReportEventDto(string Kind, string? Code, string? Note, DateTimeOffset At);

/// <summary>A case for staff: no reporter, as none is stored.</summary>
public sealed record ReportCaseDto(
    ReportSummaryDto Summary, Guid BusinessId, Guid BranchId, ReportedShopNow? Now, string? ShopAnswer,
    DateTimeOffset? ShopAnsweredAt, bool CanAskShop, IReadOnlyList<ReportTextDto> Texts,
    IReadOnlyList<ReportEventDto> History)
{
    /// <summary>
    /// The item the case is about, as customers see it now, with its price and when the shop confirmed it (BUG-055);
    /// null when customers can't see it, and for a case about the shop itself.
    /// </summary>
    public OfferCard? OfferNow { get; init; }
}

/// <summary>The body of <c>POST /v1/admin/reports/{id}/decision</c>.</summary>
public sealed record ReportDecisionRequest(string? Outcome, string? Note);

internal static class ReportErrors
{
    public static readonly Error TargetNotFound = new(ErrorCodes.NotFound, "No such shop or item.", 404);
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such report.", 404);

    /// <summary>The same words for every limit: none says that others have reported the same shop.</summary>
    public static readonly Error RateLimited =
        new(ErrorCodes.RateLimited, "Too many reports from here today. Try again later.", 429);

    public static readonly Error ConflictOfInterest = new("conflict_of_interest",
        "You have a part in this business, so another staff member must handle it.", 403);

    public static readonly Error AlreadyAnswered = new(ErrorCodes.InvalidStateTransition,
        "This report was answered already.", 422);

    public static readonly Error Closed = new(ErrorCodes.InvalidStateTransition, "This report is closed.", 422);

    public static readonly Error ShopCannotBeAsked = new(ErrorCodes.InvalidStateTransition,
        "The shop can't be asked about this report.", 422);

    public static readonly Error VersionConflict = new(ErrorCodes.VersionConflict,
        "This report changed since you read it. Reload it and try again.", 412);

    public static readonly Error PreconditionRequired = new(ErrorCodes.PreconditionRequired,
        "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired);

    public static readonly Error InvalidCursor = new(ErrorCodes.InvalidCursor, "The cursor is not valid.", 400);

    public static Error Invalid(string message) => new(ErrorCodes.ValidationFailed, message, 400);
}
