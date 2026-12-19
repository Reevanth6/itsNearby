using System.Globalization;
using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>One weekly interval of an API-40.10 request, as sent.</summary>
public sealed record RegularHoursInput(string? ScheduleKind, int? DayOfWeek, string? OpensAt, string? ClosesAt);

/// <summary>API-40.10: the branch's whole weekly schedule, every kind, replacing the one it has.</summary>
public sealed record SetBranchHoursRequest(IReadOnlyList<RegularHoursInput?>? Regular);

/// <summary>
/// A checked interval, its times as "HH:mm" ("24:00" only as a close), ready for <c>time</c> columns.
/// </summary>
public sealed record CheckedInterval(string ScheduleKind, int DayOfWeek, string OpensAt, string ClosesAt);

/// <summary>The <c>branch_hours.schedule_kind</c> values (03 §3.2), every one a provider may send.</summary>
public static class WeeklyScheduleKinds
{
    public const string Opening = ScheduleKinds.Opening;
    public const string Service = ScheduleKinds.Service;
    public const string Emergency = "EMERGENCY";

    public static readonly IReadOnlyList<string> All = [Opening, Service, Emergency];
}

/// <summary>"HH:mm" times in Asia/Kolkata (API-40.10, API-40.11): 00:00 to 23:59, and 24:00 as a close only.</summary>
public static partial class HoursOfDay
{
    public const int MinutesPerDay = 24 * 60;

    /// <summary>The minutes since midnight, or null when the text isn't such a time.</summary>
    public static int? MinutesOf(string? text, bool isClose)
    {
        if (text is null) return null;
        if (text == "24:00") return isClose ? MinutesPerDay : null;
        if (!TimePattern().IsMatch(text)) return null;
        return int.Parse(text[..2], CultureInfo.InvariantCulture) * 60
               + int.Parse(text[3..], CultureInfo.InvariantCulture);
    }

    // \z, not $: .NET's $ also matches before a final newline (developer lessons, BUG-015).
    [GeneratedRegex(@"^([01][0-9]|2[0-3]):[0-5][0-9]\z", RegexOptions.CultureInvariant)]
    private static partial Regex TimePattern();
}

/// <summary>
/// API-40.10's checks (01 §4.6; ST-053 design §3.2 as amended by §14, architect F10): each interval names a kind, an
/// ISO day (1 = Monday) and two "HH:mm" times that differ; a close before the open runs overnight into the next day,
/// and Sunday's into Monday. Within a kind, at most 3 intervals a day, and none may overlap another, an overnight
/// part counted against the next day's. Every failure is listed in <c>errors[]</c>, naming the interval.
/// </summary>
public static class BranchHoursRules
{
    private const int MaxIntervalsPerDayAndKind = 3;
    private const int DaysPerWeek = 7;
    private const int MinutesPerWeek = DaysPerWeek * HoursOfDay.MinutesPerDay;

    public static Result<IReadOnlyList<CheckedInterval>> Check(SetBranchHoursRequest request, int maxIntervals)
    {
        if (request.Regular is not { } sent)
            return Fail([new FieldError("regular", "required", "regular must be a list of intervals.")]);
        if (sent.Count > maxIntervals)
            return Fail([new FieldError("regular", "too_many_intervals",
                $"A branch may have at most {maxIntervals} intervals.")]);

        var errors = new List<(int Index, FieldError Error)>();
        var intervals = new List<(int Index, CheckedInterval Interval, int Start, int End)>();
        for (var index = 0; index < sent.Count; index++)
        {
            var (interval, error) = CheckOne(sent[index]);
            if (interval is null) errors.Add((index, ErrorAt(index, error!.Value.Code, error.Value.Text)));
            else intervals.Add((index, interval, StartOf(interval), EndOf(interval)));
        }

        errors.AddRange(CountErrors(intervals.Select(item => (item.Index, item.Interval)).ToList()));
        errors.AddRange(OverlapErrors(intervals));
        // In the order sent: an interval's own error, then its count, then its overlap (a stable sort).
        return errors.Count > 0
            ? Fail(errors.OrderBy(item => item.Index).Select(item => item.Error).ToList())
            : Result<IReadOnlyList<CheckedInterval>>.Ok(intervals.Select(item => item.Interval).ToList());
    }

    private static (CheckedInterval? Interval, (string Code, string Text)? Error) CheckOne(RegularHoursInput? input)
    {
        if (input is null) return (null, ("required", "Each interval must be an object."));
        if (input.ScheduleKind is null || !WeeklyScheduleKinds.All.Contains(input.ScheduleKind))
            return (null, ("invalid_kind", "scheduleKind must be OPENING, SERVICE or EMERGENCY."));
        if (input.DayOfWeek is not (>= 1 and <= DaysPerWeek))
            return (null, ("invalid_day", "dayOfWeek must be 1 (Monday) to 7 (Sunday)."));
        var opensAt = HoursOfDay.MinutesOf(input.OpensAt, isClose: false);
        var closesAt = HoursOfDay.MinutesOf(input.ClosesAt, isClose: true);
        if (opensAt is null || closesAt is null)
            return (null, ("invalid_time", "Times are HH:mm, 00:00 to 23:59; 24:00 only as a closing time."));
        if (opensAt == closesAt)
            return (null, ("empty_interval", "The opening and closing times must differ."));
        return (new CheckedInterval(input.ScheduleKind, input.DayOfWeek.Value, input.OpensAt!, input.ClosesAt!), null);
    }

    private static IEnumerable<(int Index, FieldError Error)> CountErrors(
        IReadOnlyList<(int Index, CheckedInterval Interval)> intervals) =>
        intervals.GroupBy(item => (item.Interval.ScheduleKind, item.Interval.DayOfWeek))
            .SelectMany(day => day.Skip(MaxIntervalsPerDayAndKind))
            .Select(item => (item.Index, ErrorAt(item.Index, "too_many_intervals",
                $"A day may have at most {MaxIntervalsPerDayAndKind} {item.Interval.ScheduleKind} intervals.")));

    /// <summary>
    /// Each interval that overlaps an earlier one of its kind, on the week's circle: an overnight close runs into the
    /// next day, and past Sunday's end into Monday. Touching intervals (one closes as the next opens) don't overlap.
    /// </summary>
    private static IEnumerable<(int Index, FieldError Error)> OverlapErrors(
        IReadOnlyList<(int Index, CheckedInterval Interval, int Start, int End)> intervals)
    {
        for (var later = 1; later < intervals.Count; later++)
        {
            var current = intervals[later];
            var earlier = intervals.Take(later).FirstOrDefault(other =>
                other.Interval.ScheduleKind == current.Interval.ScheduleKind
                && Overlaps((other.Start, other.End), (current.Start, current.End)));
            if (earlier.Interval is not null)
                yield return (current.Index, ErrorAt(current.Index, "overlap",
                    $"Overlaps regular[{earlier.Index}], day {earlier.Interval.DayOfWeek} "
                    + $"{earlier.Interval.OpensAt}–{earlier.Interval.ClosesAt}."));
        }
    }

    private static bool Overlaps((int Start, int End) first, (int Start, int End) second) =>
        PartsOf(first).Any(part => PartsOf(second).Any(other => part.Start < other.End && other.Start < part.End));

    /// <summary>A range past the week's end is two: the part to Sunday's midnight and the part from Monday's.</summary>
    private static IEnumerable<(int Start, int End)> PartsOf((int Start, int End) range) =>
        range.End <= MinutesPerWeek
            ? [range]
            : [(range.Start, MinutesPerWeek), (0, range.End - MinutesPerWeek)];

    private static int StartOf(CheckedInterval interval) =>
        (interval.DayOfWeek - 1) * HoursOfDay.MinutesPerDay + HoursOfDay.MinutesOf(interval.OpensAt, false)!.Value;

    private static int EndOf(CheckedInterval interval)
    {
        var opens = HoursOfDay.MinutesOf(interval.OpensAt, false)!.Value;
        var closes = HoursOfDay.MinutesOf(interval.ClosesAt, true)!.Value;
        var dayStart = (interval.DayOfWeek - 1) * HoursOfDay.MinutesPerDay;
        // A close before the open is the next day's (03 §3.2: closes_at < opens_at crosses midnight).
        return dayStart + closes + (closes > opens ? 0 : HoursOfDay.MinutesPerDay);
    }

    private static FieldError ErrorAt(int index, string code, string message) =>
        new($"regular[{index}]", code, message);

    private static Result<IReadOnlyList<CheckedInterval>> Fail(IReadOnlyList<FieldError> errors) =>
        Result<IReadOnlyList<CheckedInterval>>.Fail(
            ProviderErrors.Validation("Some intervals can't be saved. Fix the items listed.") with { Errors = errors });
}
