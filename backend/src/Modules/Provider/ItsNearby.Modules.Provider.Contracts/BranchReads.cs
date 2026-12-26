using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>Live statuses (03 §3.2 <c>provider.branch_live_status.status</c>).</summary>
public static class LiveStatuses
{
    /// <summary>The one the <c>liveStatus</c> filter of <c>GET /v1/search</c> accepts (API-20.1, 01 §3.5).</summary>
    public const string Available = "AVAILABLE";
}

/// <summary>
/// The week in Asia/Kolkata as the search's open-now filter counts it (ST-040 slice 2, design §11): minutes from
/// Monday 00:00 (0) to the next Monday 00:00 (<see cref="MinutesPerWeek"/>). India has one time zone and no daylight
/// saving, so the offset is fixed.
/// </summary>
public static class IndiaWeek
{
    public const int MinutesPerDay = 24 * 60;
    public const int MinutesPerWeek = 7 * MinutesPerDay;

    /// <summary>Asia/Kolkata's offset from UTC.</summary>
    public static readonly TimeSpan Offset = new(5, 30, 0);

    /// <summary>The minute of the week at a moment.</summary>
    public static int MinuteOfWeek(DateTimeOffset moment)
    {
        var local = moment.ToOffset(Offset);
        var isoDay = local.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)local.DayOfWeek;
        return (isoDay - 1) * MinutesPerDay + local.Hour * 60 + local.Minute;
    }

    /// <summary>The date at a moment.</summary>
    public static DateOnly LocalDate(DateTimeOffset moment) => DateOnly.FromDateTime(moment.ToOffset(Offset).DateTime);
}

/// <summary>A span of minutes of an <see cref="IndiaWeek"/>, start included, end excluded.</summary>
public sealed record WeekMinutes(int Start, int End);

/// <summary>Dates from <see cref="From"/> to <see cref="To"/>, both included.</summary>
public sealed record DateSpan(DateOnly From, DateOnly To);

/// <summary>A span of time, start included, end excluded.</summary>
public sealed record TimeRange(DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// What the search's <c>openNow</c> and <c>liveStatus</c> filters need of a public branch (ST-040 slice 2, 01 §3.5):
/// its open periods within the window asked for (none for a closed business or hours not provided, 01 §4.6); the
/// minutes of the week its weekly hours keep open (none for a closed business, null for hours not provided) and the
/// dates in the window whose special hours override them; and, when its live status is AVAILABLE and shown (a
/// MANAGED, open business: 01 §4.7, V2-LIF-03.1), when that expires.
/// </summary>
public sealed record BranchAvailability(
    Guid BranchId, IReadOnlyList<TimeRange> OpenPeriods, IReadOnlyList<WeekMinutes>? WeeklyOpenMinutes,
    IReadOnlyList<DateSpan> SpecialDates, DateTimeOffset? LiveAvailableUntil);

/// <summary>
/// The open periods and live status of public branches, built with the profile's rule (one rule for open now). For
/// the search module's <c>branch_availability</c> writers (ARC-02.1). Both reads run in the caller's connection and
/// transaction, so the caller can lock its own row first and read the later state (CS-46).
/// </summary>
public interface IBranchAvailabilitySource
{
    /// <summary>
    /// The branches among <paramref name="branchIds"/> that are public, with their periods from
    /// <paramref name="from"/> to <paramref name="until"/>. A branch that isn't public is left out.
    /// </summary>
    Task<IReadOnlyList<BranchAvailability>> ReadAsync(IReadOnlyCollection<Guid> branchIds, DateTimeOffset from,
        DateTimeOffset until, DbTransaction transaction, CancellationToken ct);

    /// <summary>
    /// Up to <paramref name="limit"/> public branch ids after <paramref name="afterId"/>, in Postgres uuid order.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPublicBranchIdsAsync(Guid afterId, int limit, DbTransaction transaction,
        CancellationToken ct);
}

/// <summary>Today's hours, "HH:mm" in Asia/Kolkata; a whole day closes at "24:00" (01 §4.6).</summary>
public sealed record CardHours(string OpensAt, string ClosesAt);

/// <summary>A branch's live status as a card shows it (03 §4.7): current until it expires (01 §4.7).</summary>
public sealed record CardLiveStatus(string Status, DateTimeOffset SetAt, DateTimeOffset ExpiresAt, bool IsCurrent);

/// <summary>
/// The branch details a search card shows (07 SR-2 step 4, 03 §4.7): a subset of the profile (API-21.1), with no
/// point or address (LOC-05.1). <see cref="OpenNow"/> is null when hours are not provided. <see cref="PrimaryPhone"/>
/// is the branch's public primary phone, read only when <see cref="BranchCardRequest.IncludePrimaryPhones"/> (ST-041,
/// API-21.0), and null otherwise or when it has none. <see cref="HasPhone"/> says for every caller whether there is
/// one, so a guest isn't asked to sign in for none (BUG-035). <see cref="Slug"/> is the business's slug, so a card
/// links to the profile path <c>/b/{slug}-{branchId}</c> without a redirect (ST-042, architect review §11).
/// <see cref="Name"/> names the business with the branch (<see cref="BranchNames"/>, ST-051 UX §19).
/// <see cref="IsLocationApproximate"/>: the public point came from a geocoded address, so a distance to it is shown
/// as "~" (01 §4.4, ST-051 UX §12); always false for a SERVICE_AREA_ONLY branch, which has no point.
/// </summary>
public sealed record BranchCard(
    Guid BranchId, string Name, string? LocalityName, bool? OpenNow, IReadOnlyList<CardHours> TodayHours,
    CardLiveStatus? LiveStatus, string ManagementStatus, string OperationalStatus, string LocationType, string Slug,
    string? PrimaryPhone = null, bool IsLocationApproximate = false, bool HasPhone = false);

/// <summary>
/// A page's branches, the names' locale (<c>en</c> or <c>kn</c>) and the moment the cards show. Primary phones only for
/// a caller who passed the default policy (API-21.0, ST-041).
/// </summary>
public sealed record BranchCardRequest(
    IReadOnlyCollection<Guid> BranchIds, string Locale, DateTimeOffset Now, bool IncludePrimaryPhones = false);

/// <summary>The branch details of a page of search cards, in one round trip (ARC-02.1).</summary>
public interface IBranchCardSource
{
    /// <summary>
    /// Cards for the request's branches that are public, by branch id. A branch that isn't public has none.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, BranchCard>> ReadAsync(BranchCardRequest request, CancellationToken ct);
}
