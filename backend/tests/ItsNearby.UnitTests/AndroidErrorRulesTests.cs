using ItsNearby.Modules.Analytics;

namespace ItsNearby.UnitTests;

/// <summary>ST-088 slice c (design §9.2, DEC-118; security review S-1, S-8): what the Android app may report.</summary>
public sealed class AndroidErrorRulesTests
{
    private const string Release = "0123456789abcdef0123456789abcdef01234567";

    private static AndroidErrorRequest Fault() => new("handled", "TypeError", Release, 34);

    private static AndroidErrorRequest Crash(string kind = "crash") => new(kind, "other", Release, 34);

    [Fact]
    public void A_full_report_is_taken()
    {
        var report = Fault() with
        {
            Platform = "android",
            Route = "results",
            Problem = "null-check",
            CorrelationId = Guid.NewGuid().ToString(),
            IsSignedIn = true,
            Frames =
            [
                new("main.dart", 1), new("core/api_client.dart", 99_999), new("l10n/generated/app_12.dart", null),
                new("features/customer/profile/widgets/more/rows.dart", 7)
            ],
            Steps = [new("page", "home", null, 40), new("call", "/v1/search", 503, 2)]
        };

        Assert.Null(AndroidErrorRules.ProblemOf(report));
        Assert.Null(AndroidErrorRules.ProblemOf(Fault()));
    }

    [Theory]
    [InlineData("crash")]
    [InlineData("native-crash")]
    [InlineData("freeze")]
    public void A_crash_is_taken_with_its_build_or_without(string kind)
    {
        Assert.Null(AndroidErrorRules.ProblemOf(Crash(kind)));
        Assert.Null(AndroidErrorRules.ProblemOf(Crash(kind) with { Release = "unknown" }));
    }

    [Fact]
    public void A_crash_says_nothing_more()
    {
        (string Field, AndroidErrorRequest Report)[] wrong =
        [
            ("Name", Crash() with { Name = "TypeError" }), ("Route", Crash() with { Route = "home" }),
            ("Problem", Crash() with { Problem = "null-check" }), ("Frames", Crash() with { Frames = [] }),
            ("Steps", Crash() with { Steps = [] }),
            ("CorrelationId", Crash() with { CorrelationId = Guid.NewGuid().ToString() }),
            ("IsSignedIn", Crash() with { IsSignedIn = false })
        ];

        Assert.All(wrong, item => Assert.Equal(item.Field, AndroidErrorRules.ProblemOf(item.Report),
            ignoreCase: true));
        // A field added later must be decided here too.
        string[] itHas = ["Platform", "Kind", "Release", "AndroidVersion"];
        Assert.Equal(typeof(AndroidErrorRequest).GetProperties().Select(field => field.Name).Except(itHas).Order(),
            wrong.Select(item => item.Field).Order());
    }

    [Fact]
    public void Every_field_is_from_a_list_or_in_range()
    {
        (string Field, AndroidErrorRequest Report)[] wrong =
        [
            ("kind", Fault() with { Kind = null }), ("kind", Fault() with { Kind = "script" }), // the web's
            ("kind", Fault() with { Kind = "Crash" }), ("name", Fault() with { Name = null }),
            ("name", Fault() with { Name = "Ramesh 98450" }), ("release", Fault() with { Release = null }),
            ("release", Fault() with { Release = "unknown" }), ("release", Fault() with { Release = "local" }),
            ("release", Crash() with { Release = Release + "\n" }), ("release", Crash() with { Release = null }),
            ("androidVersion", Fault() with { AndroidVersion = null }),
            ("androidVersion", Fault() with { AndroidVersion = 20 }),
            ("androidVersion", Crash() with { AndroidVersion = 100 }),
            ("problem", Fault() with { Problem = "my phone is 98450" }),
            ("correlationId", Fault() with { CorrelationId = "98450 12345" }),
            ("steps", Fault() with { Steps = [new("typed", "x", null, 1)] })
        ];

        Assert.All(wrong, item => Assert.Equal(item.Field, AndroidErrorRules.ProblemOf(item.Report)));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("package:itsnearby/main.dart", 1)]
    [InlineData("core/api_client.dart\n", 1)]
    [InlineData("core/api_client.dart.dart", 1)]
    [InlineData("core/../main.dart", 1)]
    [InlineData("core/Ramesh.dart", 1)]
    [InlineData("core/mg road.dart", 1)]
    [InlineData("core/98450_12345.dart", 1)]
    [InlineData("core/984/501.dart", 1)] // the digits of the whole path
    [InlineData("core/१.dart", 1)] // a digit of another script
    [InlineData("core/a/b/c/d/e/f.dart", 1)]
    [InlineData("core/abcdefghijabcdefghijabcdefghijabcdefghijk.dart", 1)]
    [InlineData("other/api_client.dart", 1)]
    [InlineData("core.dart", 1)]
    [InlineData("core/api_client.dart", 0)]
    [InlineData("core/api_client.dart", 100_000)]
    public void A_frame_is_a_place_in_the_apps_own_code(string? file, int line) =>
        Assert.Equal("frames", AndroidErrorRules.ProblemOf(Fault() with { Frames = [new(file, line)] }));

    [Fact]
    public void A_missing_frame_or_too_many_are_refused()
    {
        var frame = new AndroidErrorFrame("main.dart", 1);
        Assert.Equal("frames", AndroidErrorRules.ProblemOf(Fault() with { Frames = [null] }));
        Assert.Null(AndroidErrorRules.ProblemOf(Fault() with { Frames = Enumerable.Repeat(frame, 10).ToList() }));
        Assert.Equal("frames",
            AndroidErrorRules.ProblemOf(Fault() with { Frames = Enumerable.Repeat(frame, 11).ToList() }));
    }

    [Theory]
    [InlineData("results", "results")]
    [InlineData("/[locale]/search", "unknown")] // the web's
    [InlineData("ramesh", "unknown")]
    [InlineData(null, "unknown")]
    public void A_screen_is_one_we_know(string? route, string expected) =>
        Assert.Equal(expected, AndroidErrorRules.ScreenOf(route));
}
