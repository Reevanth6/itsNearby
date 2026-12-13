using System.Globalization;
using System.Text.Json;
using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-042 (architect review §11): the open-now cases the web's port reads too (opening-hours-cases.json), so a rule
/// change in <see cref="OpeningHours"/> (01 §4.6, PROV-05) fails here until the shared cases follow it, and then
/// fails the web's Vitest run until the port does.
/// </summary>
public sealed class SharedOpeningHoursCasesTests
{
    private const string CasesFile = "opening-hours-cases.json";
    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];
    private static readonly Lazy<IReadOnlyDictionary<string, JsonElement>> Cases = new(LoadCases);

    public static TheoryData<string> CaseNames() => new(Cases.Value.Keys);

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void The_api_answers_each_shared_case(string caseName)
    {
        var shared = Cases.Value[caseName];
        var hours = new OpeningHours(WeeklyRows(shared.GetProperty("weekly").GetString()!),
            SpecialRows(shared.GetProperty("special")));

        var state = hours.StateAt(Moment(shared.GetProperty("now").GetString()!),
            shared.GetProperty("isBusinessClosed").GetBoolean());

        Assert.Equal(ExpectedState(shared), state);
    }

    [Fact]
    public void The_shared_cases_cover_every_rule_the_port_carries()
    {
        // 19 cases at ST-042; a smaller file means a case was lost, not that a rule went away.
        Assert.True(Cases.Value.Count >= 19, $"only {Cases.Value.Count} shared cases");
    }

    private static Dictionary<string, JsonElement> LoadCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, CasesFile)));
        return document.RootElement.GetProperty("cases").EnumerateArray()
            .ToDictionary(shared => shared.GetProperty("name").GetString()!, shared => shared.Clone());
    }

    private static OpenState ExpectedState(JsonElement shared)
    {
        var openNow = shared.GetProperty("openNow");
        var nextChange = shared.GetProperty("nextChange");
        return new OpenState(
            openNow.ValueKind == JsonValueKind.Null ? null : openNow.GetBoolean(),
            nextChange.ValueKind == JsonValueKind.Null
                ? null
                : new HoursChange(Moment(nextChange.GetProperty("at").GetString()!),
                    nextChange.GetProperty("isOpenAfter").GetBoolean()));
    }

    /// <summary>
    /// "every day OPENING 09:00-18:00; 5 OPENING 20:00-02:00": the day, the schedule kind, the times.
    /// </summary>
    private static List<WeeklyInterval> WeeklyRows(string weekly)
    {
        var rows = new List<WeeklyInterval>();
        foreach (var rule in weekly.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var isEveryDay = rule.StartsWith("every day ", StringComparison.Ordinal);
            var words = (isEveryDay ? rule["every day ".Length..] : rule).Split(' ');
            var days = isEveryDay ? EveryDay : [int.Parse(words[0], CultureInfo.InvariantCulture)];
            var (kind, times) = isEveryDay ? (words[0], words[1]) : (words[1], words[2]);
            var (opensAt, closesAt) = (Time(times[..5]), Time(times[6..]));
            rows.AddRange(days.Select(day => new WeeklyInterval(kind, day, opensAt, closesAt)));
        }

        return rows;
    }

    private static List<SpecialDay> SpecialRows(JsonElement special) =>
        special.EnumerateArray().Select(row => new SpecialDay(
                Date(row.GetProperty("dateFrom").GetString()!),
                Date(row.GetProperty("dateTo").GetString()!),
                row.GetProperty("kind").GetString()!,
                OptionalTime(row.GetProperty("opensAt")),
                OptionalTime(row.GetProperty("closesAt"))))
            .ToList();

    private static TimeSpan? OptionalTime(JsonElement time) =>
        time.ValueKind == JsonValueKind.Null ? null : Time(time.GetString()!);

    /// <summary>"HH:mm"; "24:00" is a whole day, as Postgres stores it.</summary>
    private static TimeSpan Time(string text) =>
        TimeSpan.FromMinutes(int.Parse(text[..2], CultureInfo.InvariantCulture) * 60
            + int.Parse(text[3..], CultureInfo.InvariantCulture));

    private static DateOnly Date(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    private static DateTimeOffset Moment(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
