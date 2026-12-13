using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A weekly <c>provider.branch_hours</c> row (03 §3.2): ISO day (1 = Monday) and times in Asia/Kolkata. A closing
/// time before the opening time crosses midnight; <c>24:00</c> is the end of the day (01 §4.6 <c>OPEN_24H</c>).
/// </summary>
public sealed record WeeklyInterval(string ScheduleKind, int DayOfWeek, TimeSpan OpensAt, TimeSpan ClosesAt);

/// <summary>
/// A <c>provider.branch_special_hours</c> row: a holiday, a closure or special opening hours (01 §4.6).
/// </summary>
public sealed record SpecialDay(
    DateOnly DateFrom, DateOnly DateTo, string Kind, TimeSpan? OpensAt, TimeSpan? ClosesAt);

/// <summary>
/// Whether a branch is open now (null: hours not provided) and the next moment that flips (null: nothing changes
/// within <see cref="OpeningHours.LookAheadDays"/> days, or hours are unknown).
/// </summary>
public sealed record OpenState(bool? IsOpenNow, HoursChange? NextChange);

/// <summary>The next moment open now flips, and whether the branch is open after it.</summary>
public sealed record HoursChange(DateTimeOffset At, bool IsOpenAfter);

/// <summary>
/// Open now and the next change from a branch's hours (01 §4.6, PROV-05), in Asia/Kolkata. A date's effective
/// intervals are its special-hours rows if any cover it, else its weekly <c>OPENING</c> rows, or its <c>SERVICE</c>
/// rows when it has no <c>OPENING</c> rows (a service-area provider may give only those). <c>EMERGENCY</c> rows
/// never decide open now: the emergency schedule is for an "Emergency" filter, which isn't built.
/// </summary>
public sealed class OpeningHours
{
    /// <summary>How far ahead the next change is looked for: a holiday as long as the year 01 §4.6 allows.</summary>
    public const int LookAheadDays = 366;

    /// <summary>India has one time zone and no daylight saving, so Asia/Kolkata is a fixed UTC+05:30.</summary>
    public static readonly TimeSpan IndiaOffset = IndiaWeek.Offset;

    private const int MinutesPerDay = IndiaWeek.MinutesPerDay;
    private const int MinutesPerWeek = IndiaWeek.MinutesPerWeek;

    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

    private readonly IReadOnlyList<WeeklyInterval> _decidingWeekly;
    private readonly IReadOnlyList<SpecialDay> _special;

    public OpeningHours(IReadOnlyList<WeeklyInterval> weekly, IReadOnlyList<SpecialDay> special)
    {
        var opening = weekly.Where(row => row.ScheduleKind == ScheduleKinds.Opening).ToList();
        _decidingWeekly = opening.Count > 0
            ? opening
            : weekly.Where(row => row.ScheduleKind == ScheduleKinds.Service).ToList();
        _special = special;
    }

    /// <summary>The date in Asia/Kolkata at a moment.</summary>
    public static DateOnly LocalDate(DateTimeOffset moment) => IndiaWeek.LocalDate(moment);

    /// <summary>
    /// 01 §4.6's priority: a temporarily or permanently closed business is closed; a branch without weekly hours
    /// has "hours not provided"; otherwise the effective intervals decide.
    /// </summary>
    public OpenState StateAt(DateTimeOffset now, bool isBusinessClosed)
    {
        if (isBusinessClosed) return new OpenState(false, null);
        if (_decidingWeekly.Count == 0) return new OpenState(null, null);

        var today = LocalDate(now);
        var periods = OpenPeriods(today.AddDays(-1), today.AddDays(LookAheadDays));
        var horizon = now.AddDays(LookAheadDays);
        var current = periods.Find(period => period.Start <= now && now < period.End);
        if (current is not null)
            return new OpenState(true, current.End <= horizon ? new HoursChange(current.End, false) : null);

        var next = periods.Find(period => period.Start > now);
        var opening = next is not null && next.Start <= horizon ? new HoursChange(next.Start, true) : null;
        return new OpenState(false, opening);
    }

    /// <summary>
    /// Whether the branch is open at <paramref name="now"/>, from yesterday's and today's hours only (yesterday's
    /// overnight hours may still be open): a search card's <c>openNow</c> (03 §4.7), without
    /// <see cref="StateAt"/>'s year-long walk for the next change. Null when hours are not provided.
    /// </summary>
    public bool? IsOpenAt(DateTimeOffset now, bool isBusinessClosed)
    {
        if (isBusinessClosed) return false;
        if (_decidingWeekly.Count == 0) return null;

        var today = LocalDate(now);
        return OpenPeriods(today.AddDays(-1), today).Exists(period => period.Start <= now && now < period.End);
    }

    /// <summary>
    /// The open periods between <paramref name="from"/> and <paramref name="until"/>, cut to that window: what the
    /// search's open-now filter stores (ST-040 slice 2). None for a closed business or hours not provided, so
    /// either is never open (01 §4.6).
    /// </summary>
    public IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> PeriodsBetween(DateTimeOffset from,
        DateTimeOffset until, bool isBusinessClosed)
    {
        if (isBusinessClosed || _decidingWeekly.Count == 0) return [];

        return OpenPeriods(LocalDate(from).AddDays(-1), LocalDate(until))
            .Where(period => period.End > from && period.Start < until)
            .Select(period => (Max(period.Start, from), Min(period.End, until)))
            .ToList();
    }

    /// <summary>
    /// The minutes of a week in Asia/Kolkata (<see cref="IndiaWeek"/>) the weekly hours
    /// keep open, merged and in order: what the search's open-now filter matches the request's minute against on a
    /// date without special hours (ST-040 slice 2, design §11). An overnight interval runs into the next day, and
    /// Sunday's into Monday. None for a closed business; null for hours not provided (never open, 01 §4.6).
    /// </summary>
    public IReadOnlyList<(int Start, int End)>? WeeklyOpenMinutes(bool isBusinessClosed)
    {
        if (isBusinessClosed) return [];
        if (_decidingWeekly.Count == 0) return null;

        var ranges = new List<(int Start, int End)>();
        foreach (var row in _decidingWeekly)
        {
            var dayStart = (row.DayOfWeek - 1) * MinutesPerDay;
            // Whole minutes are exact; a time with seconds rounds inwards, so the filter fails closed (01 §4.6).
            var start = dayStart + (int)Math.Ceiling(row.OpensAt.TotalMinutes);
            var end = dayStart + (int)row.ClosesAt.TotalMinutes + (row.ClosesAt > row.OpensAt ? 0 : MinutesPerDay);
            if (end <= MinutesPerWeek)
            {
                ranges.Add((start, end));
                continue;
            }

            ranges.Add((start, MinutesPerWeek));
            ranges.Add((0, end - MinutesPerWeek));
        }

        return MergedMinutes(ranges.Where(range => range.End > range.Start).OrderBy(range => range.Start));
    }

    /// <summary>
    /// The date spans of special-hours rows (holidays, closures, special hours) this instance holds: on those dates
    /// the weekly minutes don't decide (<see cref="EffectiveIntervals"/>).
    /// </summary>
    public IReadOnlyList<(DateOnly From, DateOnly To)> SpecialDates() =>
        _special.Select(day => (day.DateFrom, day.DateTo)).ToList();

    /// <summary>
    /// A date's effective intervals in Asia/Kolkata (a search card's <c>todayHours</c>): none for a closed business
    /// or hours not provided.
    /// </summary>
    public IReadOnlyList<(TimeSpan OpensAt, TimeSpan ClosesAt)> IntervalsOn(DateOnly date, bool isBusinessClosed) =>
        isBusinessClosed || _decidingWeekly.Count == 0
            ? []
            : EffectiveIntervals(date).OrderBy(interval => interval.OpensAt).ToList();

    private static DateTimeOffset Max(DateTimeOffset first, DateTimeOffset second) =>
        first > second ? first : second;

    private static DateTimeOffset Min(DateTimeOffset first, DateTimeOffset second) =>
        first < second ? first : second;

    /// <summary>
    /// The open periods of every date from <paramref name="firstDate"/> to <paramref name="lastDate"/>, in order,
    /// with touching or overlapping ones merged: a day open until 24:00 and the next open from 00:00 is one period.
    /// </summary>
    private List<OpenPeriod> OpenPeriods(DateOnly firstDate, DateOnly lastDate)
    {
        var periods = new List<OpenPeriod>();
        for (var date = firstDate; date <= lastDate; date = date.AddDays(1))
        {
            var midnight = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), IndiaOffset);
            foreach (var (opensAt, closesAt) in EffectiveIntervals(date))
            {
                // A closing time before the opening time crosses midnight into the next date.
                var end = closesAt > opensAt ? midnight + closesAt : midnight + OneDay + closesAt;
                periods.Add(new OpenPeriod(midnight + opensAt, end));
            }
        }

        return Merged(periods.OrderBy(period => period.Start));
    }

    /// <summary>
    /// A date's special rows if any cover it (a <c>CLOSED</c> one wins; <c>EMERGENCY_ONLY</c> adds nothing; each
    /// <c>SPECIAL_HOURS</c> row adds its interval), else the weekly rows of its day.
    /// </summary>
    private IEnumerable<(TimeSpan OpensAt, TimeSpan ClosesAt)> EffectiveIntervals(DateOnly date)
    {
        var covering = _special.Where(day => day.DateFrom <= date && date <= day.DateTo).ToList();
        if (covering.Count > 0)
        {
            return covering.Any(day => day.Kind == SpecialDayKinds.Closed)
                ? []
                : covering.Where(day => day.Kind == SpecialDayKinds.SpecialHours)
                    .SelectMany(SpecialInterval);
        }

        var isoDay = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
        return _decidingWeekly.Where(row => row.DayOfWeek == isoDay).Select(row => (row.OpensAt, row.ClosesAt));
    }

    /// <summary>A special row's interval; ck_special_times sets both times, and a row without them adds none.</summary>
    private static IEnumerable<(TimeSpan OpensAt, TimeSpan ClosesAt)> SpecialInterval(SpecialDay day) =>
        day is { OpensAt: { } opensAt, ClosesAt: { } closesAt } ? [(opensAt, closesAt)] : [];

    private static List<OpenPeriod> Merged(IEnumerable<OpenPeriod> orderedPeriods)
    {
        var merged = new List<OpenPeriod>();
        foreach (var period in orderedPeriods)
        {
            if (merged.Count > 0 && period.Start <= merged[^1].End)
            {
                if (period.End > merged[^1].End) merged[^1] = merged[^1] with { End = period.End };
                continue;
            }

            merged.Add(period);
        }

        return merged;
    }

    private static List<(int Start, int End)> MergedMinutes(IEnumerable<(int Start, int End)> orderedRanges)
    {
        var merged = new List<(int Start, int End)>();
        foreach (var range in orderedRanges)
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                if (range.End > merged[^1].End) merged[^1] = (merged[^1].Start, range.End);
                continue;
            }

            merged.Add(range);
        }

        return merged;
    }

    private sealed record OpenPeriod(DateTimeOffset Start, DateTimeOffset End);
}

/// <summary>The <c>branch_hours.schedule_kind</c> values that decide open now (03 §3.2).</summary>
public static class ScheduleKinds
{
    public const string Opening = "OPENING";
    public const string Service = "SERVICE";
}

/// <summary>The <c>branch_special_hours.kind</c> values that change a date's hours (03 §3.2).</summary>
public static class SpecialDayKinds
{
    public const string Closed = "CLOSED";
    public const string SpecialHours = "SPECIAL_HOURS";
}
