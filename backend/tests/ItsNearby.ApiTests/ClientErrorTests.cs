using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ItsNearby.Modules.Analytics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.ApiTests;

/// <summary>
/// <c>POST /v1/events/client-error</c> (ST-088 design §3, §4; DEC-080): a browser with no account reports a fault,
/// which is counted and written as one line that holds nothing personal. No database is needed, so a fault is heard
/// even when it is down.
/// </summary>
public sealed class ClientErrorTests
{
    private const string Path = "/v1/events/client-error";
    private const string Release = "0123456789abcdef0123456789abcdef01234567";
    private const string Phone = "Mozilla/5.0 (Linux; Android 10; K) Chrome/143.0.0.0 Mobile Safari/537.36";

    [Fact]
    public async Task A_guests_report_is_one_line_with_what_helps_and_nothing_else()
    {
        await using var host = new Host();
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
        await using var host = new Host();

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
        await using var host = new Host();

        var refused = await host.SendAsync(new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.DoesNotContain("98450", await refused.Content.ReadAsStringAsync());
        Assert.Equal([$"A web fault report was refused for its {field}"], host.Lines(LogLevel.Information));
        Assert.Empty(host.Lines(LogLevel.Warning));
    }

    [Fact]
    public async Task Refusals_are_written_a_few_times_not_once_each()
    {
        await using var host = new Host(new() { ["Analytics:ClientErrors:LinesPerErrorPerHour"] = "2" });

        for (var report = 0; report < 5; report++) await host.SendAsync(new { kind = "nonsense" });

        Assert.Equal(2, host.Lines(LogLevel.Information).Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // no Content-Length to believe
    public async Task A_report_over_8_kb_is_refused_unread(bool saysItsLength)
    {
        await using var host = new Host();
        var kind = new string('x', ClientErrorEndpoint.MaximumBodyBytes);
        var bytes = Encoding.UTF8.GetBytes($"{{\"kind\":\"{kind}\"}}");
        HttpContent content = saysItsLength ? new ByteArrayContent(bytes) : new StreamContent(new Unmeasured(bytes));
        content.Headers.ContentType = new("application/json");

        // Straight to the server: the test client's handlers would measure the content first.
        using var client = new HttpClient(host.ServerHandler());
        var refused = await client.PostAsync(new Uri("http://localhost" + Path), content);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        Assert.Contains("payload_too_large", await refused.Content.ReadAsStringAsync());
        Assert.Empty(host.Lines(LogLevel.Warning));
    }

    [Fact]
    public async Task Only_json_is_taken_so_another_site_s_page_must_ask_first()
    {
        await using var host = new Host(new() { ["Web:AllowedOrigins:0"] = "https://web.example" });
        var plain = new StringContent("{\"kind\":\"script\"}", Encoding.UTF8, "text/plain");

        var untyped = new ByteArrayContent(Encoding.UTF8.GetBytes("{\"kind\":\"script\"}"));

        // Another type, or none, finds no such endpoint (Program.cs, the fallback).
        Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(plain)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(untyped)).StatusCode);

        foreach (var (origin, isAllowed) in new[] { ("https://web.example", true), ("https://evil.example", false) })
        {
            var preflight = new HttpRequestMessage(HttpMethod.Options, Path);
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
        await using var host = new Host(new()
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
        await using var host = new Host(new()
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
        await using var host = new Host(new() { ["Analytics:ClientErrors:LinesPerErrorPerHour"] = "1" });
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
        await using var host = new Host();
        await host.SendAsync(Fault());

        Assert.Equal(16, host.Series.Count(series => series.Value == 0));
        Assert.DoesNotContain(host.Series, series => series.Kind == "refused" || series.Surface == "refused");
    }

    private static object Fault(string route = "/provider", string symbol = "offers") =>
        new { kind = "script", name = "TypeError", route, release = Release, symbol };

    /// <summary>A stream that can't say how long it is, so the request is sent in chunks.</summary>
    private sealed class Unmeasured(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class Host : IAsyncDisposable, ILoggerProvider
    {
        private readonly ApiFactory _factory;
        private readonly WebApplicationFactory<Program> _withLogs;
        private readonly MeterListener _listener = new();
        private readonly ConcurrentQueue<(LogLevel Level, string Message)> _lines = new();
        private readonly ConcurrentQueue<(long Value, string Kind, string Surface)> _series = new();
        private readonly ConcurrentQueue<object?> _failedCalls = new();

        public Host(Dictionary<string, string?>? settings = null)
        {
            _factory = new ApiFactory(settings: settings, clientIpAddress: IPAddress.Parse("203.0.113.9"));
            _withLogs = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton<ILoggerProvider>(this)));
            Client = _withLogs.CreateClient();
            Client.DefaultRequestHeaders.UserAgent.ParseAdd(Phone);
            // Listened to once the host is up (its meters are its own); its zeros went out before, so again here.
            var meters = _withLogs.Services.GetRequiredService<IMeterFactory>();
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Name == ClientErrorMetrics.ErrorsTotal
                    && ReferenceEquals(instrument.Meter.Scope, meters))
                    listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
                _series.Enqueue((value, (string)tags[0].Value!, (string)tags[1].Value!)));
            _listener.Start();
            _withLogs.Services.GetRequiredService<ClientErrorMetrics>().RecordZeros();
        }

        public HttpClient Client { get; }

        /// <summary>The lines' <c>FailedCallId</c>, as the logger was given it.</summary>
        public IReadOnlyCollection<object?> FailedCalls => _failedCalls;

        public IReadOnlyCollection<(long Value, string Kind, string Surface)> Series => _series;

        public HttpMessageHandler ServerHandler() => _withLogs.Server.CreateHandler();

        public Task<HttpResponseMessage> SendAsync(object report) => SendAsync(JsonContent.Create(report));

        public Task<HttpResponseMessage> SendAsync(HttpContent content) => Client.PostAsync(Path, content);

        public List<string> Lines(LogLevel level) =>
            _lines.Where(line => line.Level == level).Select(line => line.Message).ToList();

        public long Counted(string kind, string surface) =>
            _series.Where(series => series.Kind == kind && series.Surface == surface).Sum(series => series.Value);

        public ILogger CreateLogger(string categoryName) =>
            categoryName == typeof(ClientErrorRequest).FullName ? new LineLogger(_lines, _failedCalls) : Quiet.Instance;

        public void Dispose()
        {
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _withLogs.DisposeAsync();
            await _factory.DisposeAsync();
            _listener.Dispose();
        }

        private sealed class LineLogger(ConcurrentQueue<(LogLevel, string)> lines,
            ConcurrentQueue<object?> failedCalls) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lines.Enqueue((logLevel, formatter(state, exception)));
                if (state is IEnumerable<KeyValuePair<string, object?>> values)
                    foreach (var value in values.Where(value => value.Key == "FailedCallId"))
                        failedCalls.Enqueue(value.Value);
            }
        }

        private sealed class Quiet : ILogger
        {
            public static readonly Quiet Instance = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => false;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
            }
        }
    }
}
