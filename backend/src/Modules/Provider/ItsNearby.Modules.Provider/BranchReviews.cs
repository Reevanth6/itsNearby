using System.Globalization;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A staff decision on a flagged branch (ST-051 design §26.4, §31): <c>CLEAR</c> or <c>REJECT</c>, the staff member's
/// own reason code (OPS-01.3, security S-16) and a note for the audit log, which the owner never sees.
/// </summary>
public sealed record BranchReviewDecisionRequest(string? Decision, string? ReasonCode, string? Note);

/// <summary>A decision's answer (architect F9): the branch and its new version, for the next If-Match.</summary>
public sealed record BranchReviewDecisionDto(Guid BranchId, int Version);

/// <summary>A point as staff compare them (design §26.3): public, or what the owner proposed for the public.</summary>
public sealed record ReviewPointDto(double Lat, double Lon, string? AddressText, string? LocalityName, string? Pincode,
    string? Source, int? AccuracyM);

/// <summary>
/// One of a branch's last location changes: when, how the point was found, how far it moved, why it was flagged,
/// and the role its author holds now (security S-17), never who it was.
/// </summary>
public sealed record LocationChangeDto(DateTimeOffset OccurredAt, string Source, int? MovedMetres, string? Reason,
    string ActorRole);

/// <summary>
/// API (design §26.3, §31): a branch whose location waits for staff. <see cref="Current"/> is the public location
/// customers see now, null for a draft, whose flagged point is <see cref="Proposed"/>.
/// </summary>
public sealed record LocationReviewItemDto(Guid BranchId, string BranchName, Guid BusinessId, string BusinessName,
    string Status, string LocationType, int Version, string Reason, DateTimeOffset FlaggedSince,
    ReviewPointDto? Current, ReviewPointDto? Proposed, int? DistanceMetres, int ChangesIn30Days,
    IReadOnlyList<LocationChangeDto> RecentChanges);

/// <summary>One of a branch's last phone changes: when, the public numbers before it, its author's role now.</summary>
public sealed record ContactChangeDto(DateTimeOffset OccurredAt, IReadOnlyList<string> PreviousPhones,
    string ActorRole);

/// <summary>
/// API (design §26.3, §31): a branch flagged for its 4th phone change in 30 days (DEC-050), with the public numbers
/// customers see now. No location field: the branch may be a service-area provider's (LOC-05, security S-18).
/// </summary>
public sealed record ContactReviewItemDto(Guid BranchId, string BranchName, Guid BusinessId, string BusinessName,
    string Status, string LocationType, int Version, string Reason, DateTimeOffset FlaggedSince,
    IReadOnlyList<string> Phones, int ChangesIn30Days, IReadOnlyList<ContactChangeDto> RecentChanges);

/// <summary>What a location decision writes (design §31, architect F1).</summary>
public enum LocationDecisionWrite
{
    /// <summary>CLEAR of a waiting point: it becomes the public one, with its locality and pincode.</summary>
    TakePending,

    /// <summary>The flag ends and whatever waited is dropped; the public location stays.</summary>
    DropFlag,

    /// <summary>REJECT of a draft's flagged point: the owner must set a location again.</summary>
    RemoveDraftPoint
}

/// <summary>The decisions and staff reason codes of design §31 (security S-16), and the checks of a request.</summary>
public static class BranchReviewDecisions
{
    public const string Clear = "CLEAR";
    public const string Reject = "REJECT";
    public const string Other = "OTHER";
    public const int MaximumNoteLength = 500;

    /// <summary>UX §29: a note that must explain says something, in at least this many characters.</summary>
    public const int MinimumRequiredNoteLength = 10;

    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> LocationReasons =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Clear] = new HashSet<string>(StringComparer.Ordinal) { "LOCATION_CONFIRMED", "OWNER_CONFIRMED" },
            [Reject] = new HashSet<string>(StringComparer.Ordinal)
            {
                "LOCATION_NOT_CONFIRMED", "SUSPECTED_TAKEOVER", Other
            }
        };

    /// <summary>DEC-053 item 1: the phone flag's only action is "mark as checked".</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ContactReasons =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Clear] = new HashSet<string>(StringComparer.Ordinal) { "PHONES_CONFIRMED" }
        };

    /// <summary>
    /// The request's first problem, or null. A note is required, in at least 10 characters, for every REJECT and for
    /// <c>OTHER</c>; any note is at most 500 (UTF-16 code units, as every text limit here).
    /// </summary>
    public static Error? ProblemOf(BranchReviewDecisionRequest request,
        IReadOnlyDictionary<string, IReadOnlySet<string>> allowed)
    {
        if (request.Decision is null || !allowed.TryGetValue(request.Decision, out var reasons))
            return ProviderErrors.Validation($"decision must be one of {Listed(allowed.Keys)}.");
        if (request.ReasonCode is null || !reasons.Contains(request.ReasonCode))
            return ProviderErrors.Validation($"reasonCode must be one of {Listed(reasons)} for {request.Decision}.");
        var note = request.Note?.Trim() ?? "";
        if (note.Length > MaximumNoteLength)
            return ProviderErrors.Validation($"note must be at most {MaximumNoteLength} characters.");
        // OTHER is a REJECT code, so every note it needs is a REJECT's.
        return request.Decision == Reject && note.Length < MinimumRequiredNoteLength
            ? ProviderErrors.Validation($"note must say why, in at least {MinimumRequiredNoteLength} characters.")
            : null;
    }

    /// <summary>
    /// CLEAR takes a waiting point; otherwise it only ends the flag. REJECT drops a waiting point; a draft's flagged
    /// point, stored as its public one, is removed. A branch past DRAFT never loses its public point here: with
    /// nothing waiting (a row flagged before slice 5) the flag alone ends.
    /// </summary>
    public static LocationDecisionWrite WriteOf(string decision, BranchRow branch)
    {
        if (decision == Clear)
            return branch.HasPendingLocation ? LocationDecisionWrite.TakePending : LocationDecisionWrite.DropFlag;
        return branch.HasPendingLocation || !branch.IsDraft
            ? LocationDecisionWrite.DropFlag
            : LocationDecisionWrite.RemoveDraftPoint;
    }

    private static string Listed(IEnumerable<string> values) => string.Join(", ", values.Order(StringComparer.Ordinal));
}

/// <summary>
/// The role a change's author holds on the business now (security S-17): <c>OWNER</c>, <c>BRANCH_MANAGER</c> of this
/// branch, or <c>NONE</c> (no role any more, a draft's creator, or a deleted account).
/// </summary>
public static class ActorRoles
{
    public const string Owner = ProviderRoleNames.Owner;
    public const string BranchManager = ProviderRoleNames.BranchManager;
    public const string None = "NONE";

    public static string Of(IReadOnlyList<ProviderRoleHolding> holdings, Guid? actorId, Guid businessId,
        Guid branchId)
    {
        var held = holdings.Where(holding => holding.UserId == actorId && holding.BusinessId == businessId).ToList();
        if (held.Any(holding => holding.Role == ProviderRoleNames.Owner)) return Owner;
        return held.Any(holding => holding.Role == ProviderRoleNames.BranchManager && holding.BranchId == branchId)
            ? BranchManager
            : None;
    }
}

/// <summary>
/// The staff lists' cursor (design §31, architect F6): the last row's flag time and branch id, as the verification
/// queue's plain <c>ticks_id</c> keyset. Staff only, so not signed.
/// </summary>
public static class FlagCursor
{
    public static string Of(DateTimeOffset flaggedSince, Guid branchId) =>
        $"{flaggedSince.UtcTicks.ToString(CultureInfo.InvariantCulture)}_{branchId}";

    /// <summary>False for a cursor this server didn't make; a missing cursor is the first page.</summary>
    public static bool TryRead(string? cursor, out (DateTimeOffset FlaggedSince, Guid BranchId)? after)
    {
        after = null;
        if (cursor is null) return true;
        var parts = cursor.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture,
                out var ticks) || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParse(parts[1], out var id))
            return false;
        after = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }

    public static readonly Error Invalid = new(ErrorCodes.InvalidCursor, "Unknown cursor.",
        StatusCodes.Status400BadRequest);
}

/// <summary>The decisions' refusals (design §31, architect F8). Each says what staff can do next.</summary>
public static class BranchReviewErrors
{
    /// <summary>No branch, an archived one, or one not flagged now: decided by someone else, or changed back.</summary>
    public static readonly Error NotFlagged = new(ErrorCodes.NotFound,
        "This branch no longer needs a check: someone decided it, or the owner archived it or changed it back.",
        StatusCodes.Status404NotFound);

    /// <summary>01 "Platform staff vs business roles", J10 (security S-14).</summary>
    public static readonly Error ConflictOfInterest = new(VerificationErrors.ConflictOfInterestCode,
        "You hold a role on this business, claim it, or made one of its recent changes, so another staff member "
        + "must decide.", StatusCodes.Status403Forbidden);

    /// <summary>Security S-13: CLEAR checks the waiting point again under the lock.</summary>
    public static readonly Error ProposedLocationUnusable = new(ProviderErrors.CoverageOutsideServiceRegionCode,
        "The proposed location is outside Bengaluru or its locality no longer exists. Keep the current location "
        + "instead.", StatusCodes.Status422UnprocessableEntity);
}
