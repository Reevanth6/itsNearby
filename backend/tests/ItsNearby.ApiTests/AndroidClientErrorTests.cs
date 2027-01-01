using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using static ItsNearby.ApiTests.ClientErrorHost;

namespace ItsNearby.ApiTests;

/// <summary>
/// The Android app's reports to the same address (ST-088 design §9.2, §9.4; DEC-118): only its own fields and words,
/// and neither platform's flood hides the other's faults.
/// </summary>
public sealed class AndroidClientErrorTests
{
    [Fact]
    public async Task The_apps_fault_is_one_line_with_what_helps_and_nothing_else()
    {
        await using var host = new ClientErrorHost();
        var correlationId = Guid.NewGuid().ToString();

        var answer = await host.SendAsync(new
        {
            platform = "android", kind = "handled", name = "TypeError", route = "business", release = Release,
            androidVersion = 34, problem = "wrong-type", correlationId, isSignedIn = true,
            frames = new object[]
            {
                new { file = "core/api_answer.dart", line = 21 }, new { file = "core/profile/branch_profile.dart" },
                new { file = "main.dart", line = 3 }, new { file = "core/ramesh_owes_money/flat_12.dart", line = 1 }
            },
            steps = new object[]
            {
                new { kind = "page", what = "results", secondsBefore = 9 },
                new { kind = "page", what = "ramesh", secondsBefore = 8 },
                new { kind = "call", what = "/v1/branches/{id}", status = 500, secondsBefore = 2 },
                new { kind = "call", what = "/v1/branches/ramesh", status = 200, secondsBefore = 1 }
            }
        });

        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
        var line = Assert.Single(host.Lines(LogLevel.Warning));
        Assert.StartsWith($"App fault handled TypeError on business, failed call {correlationId}: ", line);
        using var details = JsonDocument.Parse(line[line.IndexOf('{')..]);
        var root = details.RootElement;
        Assert.Equal(["release", "androidVersion", "problem", "frames", "steps", "isSignedIn"],
            root.EnumerateObject().Select(field => field.Name));
        Assert.Equal(21, root.GetProperty("frames")[0].GetProperty("line").GetInt32());
        Assert.Equal(["core/api_answer.dart", "core/profile/branch_profile.dart", "main.dart", "unknown"],
            root.GetProperty("frames").EnumerateArray().Select(frame => frame.GetProperty("file").GetString()));
        Assert.Equal(["results", "unknown", "/v1/branches/{id}", "unknown"],
            root.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("what").GetString()));
        Assert.DoesNotContain("ramesh", line);
        Assert.Equal(1, host.Counted("handled", "android"));
    }

    [Fact]
    public async Task A_fault_with_no_place_in_our_code_is_still_one_line()
    {
        await using var host = new ClientErrorHost();

        var answer = await host.SendAsync(new
        {
            platform = "android", kind = "framework", name = "FlutterError", release = Release, androidVersion = 34
        });

        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
        Assert.StartsWith("App fault framework FlutterError on unknown", Assert.Single(host.Lines(LogLevel.Warning)));
    }

    [Theory]
    [InlineData("""{"kind":"script"}""", "kind")] // the web's word
    [InlineData("""{"kind":"handled","symbol":"Ramesh 98450"}""", "body")] // the web's field
    [InlineData("""{"kind":"handled","frames":[{"file":"main.dart","column":98450}]}""", "body")]
    [InlineData("""{"kind":"handled","locale":"en","message":"Ramesh 98450"}""", "body")]
    [InlineData("""{"kind":"handled","androidVersion":"34"}""", "body")]
    public async Task The_app_may_say_only_what_is_its_own(string fields, string field)
    {
        await using var host = new ClientErrorHost();
        var body = $$"""{"platform":"android","name":"TypeError","release":"{{Release}}",{{fields[1..]}}""";

        var refused = await host.SendAsync(new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal([$"Fault report from the app refused for its {field}"], host.Lines(LogLevel.Information));
        Assert.Empty(host.Lines(LogLevel.Warning));
        Assert.Equal(1, host.Counted("refused", "android")); // the alert hears of it
    }

    [Theory]
    [InlineData("\"ios\"", "platform")]
    [InlineData("\"web\"", "platform")]
    [InlineData("\"\"", "platform")]
    [InlineData("\"Android\"", "platform")]
    [InlineData("\" android\"", "platform")]
    [InlineData("\"android\\n\"", "platform")]
    [InlineData("34", "body")]
    public async Task Any_other_platform_is_refused_and_never_taken_for_the_web(string platform, string field)
    {
        await using var host = new ClientErrorHost();
        var body = $$"""{"platform":{{platform}},"kind":"script","name":"TypeError","release":"local"}""";

        var refused = await host.SendAsync(new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal([$"Fault report from the web refused for its {field}"], host.Lines(LogLevel.Information));
        Assert.Empty(host.Lines(LogLevel.Warning));
    }

    [Fact]
    public async Task Crashes_of_one_build_can_t_hide_another_builds_nor_the_webs_faults()
    {
        await using var host = new ClientErrorHost(new()
        {
            ["Analytics:ClientErrors:PerAddressPerMinute"] = "50", ["Analytics:ClientErrors:DistinctPerHour"] = "3",
            ["Analytics:ClientErrors:DistinctPerAddressPerHour"] = "2", ["Analytics:ClientErrors:ReservedPerHour"] = "1"
        });
        var newBuild = Release.Replace('0', 'f');
        for (var report = 0; report < 4; report++) await host.SendAsync(Crash(Release));
        await host.SendAsync(Crash(newBuild));
        await host.SendAsync(Crash("unknown")); // this address's third different one: no room
        await host.SendAsync(Fault());

        var lines = host.Lines(LogLevel.Warning);
        Assert.Equal(4, lines.Count); // two of the first build, one of the new one, and the web's
        Assert.StartsWith("App fault crash other on unknown", lines[2]);
        Assert.Contains(newBuild, lines[2]);
        Assert.StartsWith("Web fault", lines[3]);
        Assert.Equal(6, host.Counted("crash", "android"));
    }

    [Fact]
    public async Task Every_call_the_app_can_name_is_one_of_ours()
    {
        // The app's own list (fault_words.dart), which its tests hold to the calls it makes.
        var words = await File.ReadAllTextAsync(Path.Combine(RepositoryRoot(), "mobile", "lib", "core",
            "faults", "fault_words.dart"));
        var templates = Regex.Matches(words, "'(/v1/[^']+)',").Select(match => match.Groups[1].Value).ToList();
        await using var host = new ClientErrorHost();
        var calls = host.Calls;

        Assert.True(templates.Count > 40);
        Assert.All(templates, template => Assert.Equal(template, calls.KnownOrUnknown(template)));
        Assert.Equal("unknown", calls.KnownOrUnknown("/v1/ramesh"));
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "mobile"))) folder = folder.Parent!;
        return folder.FullName;
    }

    private static object Crash(string release) =>
        new { platform = "android", kind = "crash", name = "other", release, androidVersion = 34 };
}
