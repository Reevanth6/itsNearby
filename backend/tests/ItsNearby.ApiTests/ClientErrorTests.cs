using System.Net;
using System.Text;
using System.Text.Json;
using ItsNearby.Modules.Analytics;
using Microsoft.Extensions.Logging;
using static ItsNearby.ApiTests.ClientErrorHost;

namespace ItsNearby.ApiTests;

/// <summary>
/// <c>POST /v1/events/client-error</c> (ST-088 design §3, §4; DEC-080): a browser with no account reports a fault,
/// which is counted and written as one line that holds nothing personal. No database is needed, so a fault is heard
/// even when it is down.
/// </summary>
public sealed class ClientErrorTests
{
    [Fact]
    public async Task A_guests_report_is_one_line_with_what_helps_and_nothing_else()
    {
        await using var host = new ClientErrorHost();
        var branch = Guid.NewGuid();
        var correlationId = Guid.NewGuid().ToString();

        var answer = await host.SendAsync(new
        {
            kind = "render", name = "TypeError", route = "/[locale]/search", release = Release, reactCode = 418,
            problem = "read-of-undefined", symbol = "offers", code = "ramesh-lives-here", correlationId,
            screen = "small", locale = "en",
            isOnline = true, isSignedIn = false,
            frames = new[]
            {
                new { file = "chunks/app/[locale]/search/page-0f1e2d3c4b5a6978.js", line = 1, column = 4821 },
                new { file = "chunks/app/Ramesh/page-0f1e2d3c4b5a6978.js", line = 1, column = 1 }
            },
            steps = new object[]
            {
                new { kind = "page", what = "/[locale]", secondsBefore = 30 },
                new { kind = "page", what = "/en/b/meera-tailors", secondsBefore = 20 },
                new { kind = "call", what = "/v1/branches/{id}/offers", status = 503, secondsBefore = 2 },
                new { kind = "call", what = $"/v1/branches/{branch}", status = 200, secondsBefore = 1 }
            },
            message = "Call Ramesh on 98450 12345"
        });

        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
        var line = Assert.Single(host.Lines(LogLevel.Warning));
        Assert.StartsWith($"Web fault render TypeError on /[locale]/search, failed call {correlationId}: ", line);
        using var details = JsonDocument.Parse(line[line.IndexOf('{')..]);
        var root = details.RootElement;
        Assert.Equal("offers", root.GetProperty("symbol").GetString());
        Assert.Equal(418, root.GetProperty("reactCode").GetInt32());
        Assert.Equal(Guid.Parse(correlationId), host.FailedCalls.Single()); // a value of its own, never masked
        Assert.Equal("chrome 143", root.GetProperty("browser").GetString());
        Assert.Equal("android", root.GetProperty("system").GetString());
        Assert.Equal(4821, root.GetProperty("frames")[0].GetProperty("column").GetInt32());
        Assert.Equal("other", root.GetProperty("unreadAnswer").GetString());
        Assert.Equal("chunks/app/unknown/page-0f1e2d3c4b5a6978.js",
            root.GetProperty("frames")[1].GetProperty("file").GetString());
        Assert.Equal(["/[locale]", "unknown", "/v1/branches/{id}/offers", "unknown"],
            root.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("what").GetString()));
        string[] personal = ["ramesh", "98450", "meera", branch.ToString(), "Mozilla", "203.0.113."];
        Assert.All(personal, absent => Assert.DoesNotContain(absent, line, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, host.Counted("render", "customer"));
    }

    [Fact]
    public async Task A_page_this_api_doesn_t_know_yet_is_still_heard()
    {
        await using var host = new ClientErrorHost();

        Assert.Equal(HttpStatusCode.Accepted, (await host.SendAsync(Fault(route: "/[locale]/new-page"))).StatusCode);

        Assert.Contains("on unknown", Assert.Single(host.Lines(LogLevel.Warning)));
        Assert.Equal(1, host.Counted("script", "unknown"));
    }

    [Theory]
    [InlineData("not json 98450 12345", "body")]
    [InlineData("null", "body")]
    [InlineData("{\"kind\":\"script\",\"name\":\"TypeError\",\"release\":\"local\",\"reactCode\":\"no 98450\"}", "body")]
    [InlineData("{\"kind\":\"script\",\"name\":\"Ramesh 98450\",\"release\":\"local\"}", "name")]
    public async Task A_report_that_breaks_a_rule_is_refused_and_only_the_field_is_logged(string body, string field)
    {
        await using var host = new ClientErrorHost();

        var refused = await host.SendAsync(new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.DoesNotContain("98450", await refused.Content.ReadAsStringAsync());
        Assert.Equal([$"Fault report from the web refused for its {field}"], host.Lines(LogLevel.Information));
        Assert.Empty(host.Lines(LogLevel.Warning));
    }

    [Fact]
    public async Task Refusals_are_written_a_few_times_not_once_each()
    {
        await using var host = new ClientErrorHost(new() { ["Analytics:ClientErrors:LinesPerErrorPerHour"] = "2" });

        for (var report = 0; report < 5; report++) await host.SendAsync(new { kind = "nonsense" });

        Assert.Equal(2, host.Lines(LogLevel.Information).Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // no Content-Length to believe
    public async Task A_report_over_8_kb_is_refused_unread(bool saysItsLength)
    {
        await using var host = new ClientErrorHost();
        var kind = new string('x', ClientErrorEndpoint.MaximumBodyBytes);
        var bytes = Encoding.UTF8.GetBytes($"{{\"kind\":\"{kind}\"}}");
        HttpContent content = saysItsLength ? new ByteArrayContent(bytes) : new StreamContent(new Unmeasured(bytes));
        content.Headers.ContentType = new("application/json");

        // Straight to the server: the test client's handlers would measure the content first.
        using var client = new HttpClient(host.ServerHandler());
        var refused = await client.PostAsync(new Uri("http://localhost" + Address), content);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        Assert.Contains("payload_too_large", await refused.Content.ReadAsStringAsync());
        Assert.Empty(host.Lines(LogLevel.Warning));
    }

    [Fact]
    public async Task Only_json_is_taken_so_another_site_s_page_must_ask_first()
    {
        await using var host = new ClientErrorHost(new() { ["Web:AllowedOrigins:0"] = "https://web.example" });
        var plain = new StringContent("{\"kind\":\"script\"}", Encoding.UTF8, "text/plain");

        var untyped = new ByteArrayContent(Encoding.UTF8.GetBytes("{\"kind\":\"script\"}"));

        // Another type, or none, finds no such endpoint (Program.cs, the fallback).
        Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(plain)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(untyped)).StatusCode);

        foreach (var (origin, isAllowed) in new[] { ("https://web.example", true), ("https://evil.example", false) })
        {
            var preflight = new HttpRequestMessage(HttpMethod.Options, Address);
            preflight.Headers.Add("Origin", origin);
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
            var answer = await host.Client.SendAsync(preflight);
            Assert.Equal(isAllowed, answer.Headers.Contains("Access-Control-Allow-Origin"));
        }
    }

    [Fact]
    public async Task Reports_have_their_own_limit_and_never_use_up_the_visitors()
    {
        await using var host = new ClientErrorHost(new()
        {
            ["Analytics:ClientErrors:PerAddressPerMinute"] = "3", ["RateLimiting:Guest:BurstRequests"] = "1",
            ["RateLimiting:Guest:RequestsPerMinute"] = "1"
        });
        for (var report = 0; report < 3; report++)
            Assert.Equal(HttpStatusCode.Accepted, (await host.SendAsync(Fault())).StatusCode);

        var refused = await host.SendAsync(Fault());
        var page = await host.Client.GetAsync("/v1/legal/policies");

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("60", refused.Headers.GetValues("Retry-After").Single());
        Assert.Equal(HttpStatusCode.OK, page.StatusCode); // the visitor's one request is still there
    }

    [Fact]
    public async Task A_flood_of_one_fault_is_counted_but_written_a_few_times_and_another_is_still_written()
    {
        await using var host = new ClientErrorHost(new()
        {
            ["Analytics:ClientErrors:PerAddressPerMinute"] = "50", ["Analytics:ClientErrors:LinesPerErrorPerHour"] = "2"
        });
        for (var report = 0; report < 6; report++) await host.SendAsync(Fault());
        await host.SendAsync(Fault(symbol: "hours"));

        Assert.Equal(3, host.Lines(LogLevel.Warning).Count);
        Assert.Contains("hours", host.Lines(LogLevel.Warning)[^1]);
        Assert.Equal(7, host.Counted("script", "provider"));
    }

    [Fact]
    public async Task Another_place_in_the_code_is_another_fault()
    {
        await using var host = new ClientErrorHost(new() { ["Analytics:ClientErrors:LinesPerErrorPerHour"] = "1" });
        foreach (var column in new[] { 10, 10, 20 })
            await host.SendAsync(new
            {
                kind = "script", name = "TypeError", release = Release,
                frames = new[] { new { file = "chunks/main-app-0f1e2d3c4b5a6978.js", line = 1, column } }
            });

        Assert.Equal(2, host.Lines(LogLevel.Warning).Count);
    }

    [Fact]
    public async Task Every_count_starts_at_zero_so_the_alert_sees_the_first()
    {
        await using var host = new ClientErrorHost();
        await host.SendAsync(Fault());

        // The web's 4 kinds on its 4 surfaces, and the app's 6 and its refused ones.
        Assert.Equal(23, host.Series.Count(series => series.Value == 0));
        Assert.DoesNotContain(host.Series, series => series.Kind == "refused" && series.Surface != "android");
    }

    /// <summary>A stream that can't say how long it is, so the request is sent in chunks.</summary>
    private sealed class Unmeasured(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
