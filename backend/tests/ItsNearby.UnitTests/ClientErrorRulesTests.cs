using ItsNearby.Modules.Analytics;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-088 (design §3, §4; DEC-080; security review S-2, S-3): what a report of a web fault may hold, and how many are
/// written down.
/// </summary>
public sealed class ClientErrorRulesTests
{
    private const string Release = "0123456789abcdef0123456789abcdef01234567";
    private const string Shared = "chunks/1139-191ea19310c942e3.js";

    private static ClientErrorRequest Report(string? kind = "script", string? name = "TypeError",
        string? release = Release) => new(kind, name, "/[locale]/search", release);

    [Fact]
    public void A_full_report_is_taken()
    {
        var report = Report("render") with
        {
            ReactCode = 418,
            Problem = "read-of-undefined",
            Symbol = "$offers",
            Code = "search-answer",
            CorrelationId = Guid.NewGuid().ToString(),
            Screen = "small",
            Locale = "kn",
            IsOnline = true,
            IsSignedIn = false,
            Frames =
            [
                new("chunks/app/(console)/provider/b/[businessId]/page-b1a1abf93b61c384.js", 1, 48213),
                new("chunks/app/layout-b1a1abf93b61c384.js", 1, 1), new("chunks/2962.2259652a3c7ee305.js", 2, 9),
                new("chunks/main-app-191ea19310c942e3.js", 0, 0), new(Shared, 1, 1)
            ],
            Steps = [new("page", "/[locale]", null, 40), new("call", "/v1/search", 503, 2), new("call", "/v1/me", 0, 0)]
        };

        Assert.Null(ClientErrorRules.ProblemOf(report));
        Assert.Null(ClientErrorRules.ProblemOf(Report()));
        Assert.Null(ClientErrorRules.ProblemOf(Report(release: "local")));
    }

    [Theory]
    [InlineData(null, "TypeError", Release, "kind")]
    [InlineData("other", "TypeError", Release, "kind")]
    [InlineData("script", null, Release, "name")]
    [InlineData("script", "Call Ramesh", Release, "name")]
    [InlineData("script", "TypeError", null, "release")]
    [InlineData("script", "TypeError", Release + "\n", "release")]
    [InlineData("script", "TypeError", "9845012345", "release")]
    [InlineData("script", "TypeError", "98450-12345", "release")]
    [InlineData("script", "TypeError", "12 MG Road", "release")]
    public void The_kind_name_and_release_are_required_and_known(string? kind, string? name, string? release,
        string expected) =>
        Assert.Equal(expected, ClientErrorRules.ProblemOf(Report(kind, name, release)));

    [Theory]
    [InlineData("9845012345")] // a phone
    [InlineData("Ramesh_98450_12345")]
    [InlineData("offers list")]
    [InlineData("a@b.com")]
    [InlineData("name\n")]
    [InlineData("")]
    [InlineData("abcdefghijabcdefghijabcdefghijabcdefghijk")] // 41
    public void A_symbol_is_a_name_in_our_code(string symbol) =>
        Assert.Equal("symbol", ClientErrorRules.ProblemOf(Report() with { Symbol = symbol }));

    [Fact]
    public void Every_other_field_is_from_a_list_or_in_range()
    {
        (string Field, ClientErrorRequest Report)[] wrong =
        [
            ("reactCode", Report() with { ReactCode = 0 }), ("reactCode", Report() with { ReactCode = 10_000 }),
            ("problem", Report() with { Problem = "my phone is 98450" }),
            ("correlationId", Report() with { CorrelationId = $" {Guid.NewGuid()}" }), // padded, however long
            ("correlationId", Report() with { CorrelationId = "98450 12345" }),
            ("screen", Report() with { Screen = "1080x2400" }), ("locale", Report() with { Locale = "hi" })
        ];

        Assert.All(wrong, item => Assert.Equal(item.Field, ClientErrorRules.ProblemOf(item.Report)));
    }

    [Theory]
    [InlineData("https://evil.example/x.js", 1, 1)]
    [InlineData("chrome-extension://abc/content.js", 1, 1)]
    [InlineData("chunks/../../etc/passwd.js", 1, 1)]
    [InlineData("chunks/call me on 98450.js", 1, 1)]
    [InlineData(Shared + "\n", 1, 1)]
    [InlineData("chunks/12-MG-Road/Ramesh.js", 1, 1)]
    [InlineData("chunks/9845012345-191ea19310c942e3.js", 1, 1)]
    [InlineData("chunks/app/%5Blocale%5D/page-191ea19310c942e3.js", 1, 1)] // the browser decodes it first
    [InlineData(null, 1, 1)]
    [InlineData(Shared, -1, 1)]
    [InlineData(Shared, 10_000_001, 1)]
    [InlineData(Shared, 1, -1)]
    [InlineData(Shared, 1, 10_000_001)]
    public void A_frame_is_a_place_in_our_own_scripts(string? file, int line, int column) =>
        Assert.Equal("frames", ClientErrorRules.ProblemOf(Report() with { Frames = [new(file, line, column)] }));

    [Theory]
    [InlineData(null, "/v1/search", null, 1)]
    [InlineData("typed", "/v1/search", null, 1)]
    [InlineData("call", null, null, 1)]
    [InlineData("call", "/v1/search", 99, 1)]
    [InlineData("call", "/v1/search", 600, 1)]
    [InlineData("call", "/v1/search", 200, -1)]
    [InlineData("call", "/v1/search", 200, 86_401)]
    public void A_step_is_a_page_or_a_call_within_the_day(string? kind, string? what, int? status, int secondsBefore) =>
        Assert.Equal("steps",
            ClientErrorRules.ProblemOf(Report() with { Steps = [new(kind, what, status, secondsBefore)] }));

    [Fact]
    public void A_missing_item_or_too_many_of_them_are_refused()
    {
        Assert.Equal("frames", ClientErrorRules.ProblemOf(Report() with { Frames = [null] }));
        Assert.Equal("steps", ClientErrorRules.ProblemOf(Report() with { Steps = [null] }));
        var frame = new ClientErrorFrame(Shared, 1, 1);
        var step = new ClientErrorStep("page", "/provider", null, 1);
        Assert.Null(ClientErrorRules.ProblemOf(Report() with { Frames = Enumerable.Repeat(frame, 10).ToList() }));
        Assert.Equal("frames",
            ClientErrorRules.ProblemOf(Report() with { Frames = Enumerable.Repeat(frame, 11).ToList() }));
        Assert.Equal("steps",
            ClientErrorRules.ProblemOf(Report() with { Steps = Enumerable.Repeat(step, 11).ToList() }));
    }

    [Theory]
    [InlineData("/[locale]/search", "/[locale]/search", "customer")]
    [InlineData("/provider/onboarding", "/provider/onboarding", "provider")]
    [InlineData("/admin", "/admin", "admin")]
    [InlineData("/en/b/meera-tailors-98450", "unknown", "unknown")] // an address, not a template
    [InlineData(null, "unknown", "unknown")]
    public void A_page_is_one_we_know(string? route, string page, string surface)
    {
        Assert.Equal(page, ClientErrorRules.PageOf(route));
        Assert.Equal(surface, ClientErrorRules.SurfaceOf(page));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("search", "search")]
    [InlineData("ramesh-lives-on-mg-road", "other")] // or a code of a newer web
    public void A_code_is_one_we_know(string? code, string? expected) =>
        Assert.Equal(expected, ClientErrorRules.CodeOf(code));

    [Theory]
    [InlineData(Shared, Shared)]
    [InlineData("chunks/app/layout-b1a1abf93b61c384.js", "chunks/app/layout-b1a1abf93b61c384.js")]
    [InlineData("chunks/app/(console)/layout-b1a1abf93b61c384.js", "chunks/app/(console)/layout-b1a1abf93b61c384.js")]
    [InlineData("chunks/app/[locale]/b/layout-b1a1abf93b61c384.js", "chunks/app/[locale]/b/layout-b1a1abf93b61c384.js")]
    [InlineData("chunks/app/Ramesh/MG-Road/page-b1a1abf93b61c384.js", "chunks/app/unknown/page-b1a1abf93b61c384.js")]
    [InlineData("chunks/app/[loc/page-b1a1abf93b61c384.js", "chunks/app/unknown/page-b1a1abf93b61c384.js")]
    public void A_scripts_folders_are_those_of_a_page_we_know(string file, string expected) =>
        Assert.Equal(expected, ClientErrorRules.FileOf(file));

    [Fact]
    public void Every_page_of_the_web_is_known_and_no_other()
    {
        var app = Path.Combine(RepositoryRoot(), "web", "src", "app");
        var pages = Directory.EnumerateFiles(app, "page.tsx", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(app, Path.GetDirectoryName(file)!).Split(Path.DirectorySeparatorChar))
            .Select(parts => "/" + string.Join('/', parts.Where(part => part[0] != '(')))
            // ST-092's page for an address the site doesn't have: every unknown address is its, so it is no page
            // of the list, on the web (pages.test.ts) as here.
            .Where(page => page != UnknownAddressPage);

        Assert.Equal(pages.Order(StringComparer.Ordinal), ClientErrorRules.Pages.Order(StringComparer.Ordinal));
    }

    private const string UnknownAddressPage = "/[locale]/[...rest]";

    private const string AppleKit = "AppleWebKit/537.36 (KHTML, like Gecko) ";

    [Theory]
    [InlineData("Mozilla/5.0 (Linux; Android 10; K) " + AppleKit + "Chrome/143.0.0.0 Mobile Safari/537.36",
        "chrome 143", "android")]
    [InlineData("Mozilla/5.0 (Linux; Android 10; K) " + AppleKit + "SamsungBrowser/29.0 Chrome/136.0.0.0 Mobile",
        "samsung 29", "android")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_6 like Mac OS X) " + AppleKit + "Version/26.1 Mobile Safari",
        "safari 26", "ios")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) " + AppleKit + "Chrome/143.0.0.0 Safari Edg/143.0.0.0",
        "edge 143", "windows")]
    [InlineData("Firefox/x", "firefox", "other")]
    [InlineData("call me on 98450 12345", "other", "other")]
    [InlineData("", "other", "other")]
    public void A_browser_is_a_family_and_a_version(string userAgent, string browser, string system)
    {
        Assert.Equal(browser, BrowserNames.BrowserOf(userAgent));
        Assert.Equal(system, BrowserNames.SystemOf(userAgent));
    }

    [Fact]
    public void A_flood_of_one_fault_leaves_room_for_another_and_the_hour_starts_again()
    {
        var clock = new SettableClock();
        var quota = Quota(clock, lines: 2, distinct: 3, perAddress: 2);

        Assert.Equal([true, true, false], new[] { "a", "a", "a" }.Select(whole => quota.TryTake(Fault(whole))));
        Assert.True(quota.TryTake(Fault("b")));
        Assert.False(quota.TryTake(Fault("c"))); // this address's third different fault
        Assert.True(quota.TryTake(Fault("c", address: "two")));
        Assert.True(quota.TryTake(Fault("b")));
        clock.UtcNow = clock.UtcNow.AddHours(1);
        Assert.True(quota.TryTake(Fault("c")));
        Assert.True(quota.TryTake(Fault("a")));
    }

    [Fact]
    public void Many_senders_making_faults_up_can_t_hide_one_on_a_page_nobody_reported()
    {
        // Security review S-1: the room is used up by reports that differ only in what a sender can invent.
        var quota = Quota(new SettableClock(), distinct: 20, perAddress: 10, reserved: 2);
        for (var sender = 0; sender < 5; sender++)
            for (var made = 0; made < 10; made++)
                quota.TryTake(new ReportedFault($"sender {sender}", "search", $"search {sender} {made}"));

        Assert.False(quota.TryTake(new ReportedFault("person", "search", "search, one more")));
        Assert.True(quota.TryTake(new ReportedFault("person", "sign-in", "sign-in, real")));
        Assert.True(quota.TryTake(new ReportedFault("person", "provider", "provider, real")));
        Assert.False(quota.TryTake(new ReportedFault("person", "admin", "admin, past the reserve")));
    }

    [Fact]
    public void A_refusal_is_written_a_few_times_an_hour_for_each_field()
    {
        var clock = new SettableClock();
        var quota = Quota(clock, lines: 1);

        Assert.True(quota.TryTakeRefusal("name"));
        Assert.False(quota.TryTakeRefusal("name"));
        Assert.True(quota.TryTakeRefusal("symbol"));
        clock.UtcNow = clock.UtcNow.AddHours(1);
        Assert.True(quota.TryTakeRefusal("name"));
    }

    [Fact]
    public void Thousands_of_addresses_share_one_total()
    {
        using var limiter = new ClientErrorLimiter(
            new AnalyticsOptions { ClientErrors = new() { TotalPerMinute = 25 } });

        var taken = Enumerable.Range(0, 1000).Count(host => limiter.TryAcquire($"2001:db8:{host:x}::/64"));

        Assert.Equal(25, taken);
    }

    [Fact]
    public void One_sender_s_refused_reports_leave_the_total_for_everyone_else()
    {
        using var limiter = new ClientErrorLimiter(new AnalyticsOptions
        {
            ClientErrors = new() { PerAddressPerMinute = 5, TotalPerMinute = 40 }
        });

        Assert.Equal(5, Enumerable.Range(0, 500).Count(_ => limiter.TryAcquire("198.51.100.7")));

        // Others may fall in its group or in each other's, hence not all twenty.
        Assert.InRange(Enumerable.Range(1, 20).Count(host => limiter.TryAcquire($"203.0.113.{host}")), 15, 20);
    }

    [Theory]
    [InlineData(nameof(ClientErrorOptions.PerAddressPerMinute), 0)]
    [InlineData(nameof(ClientErrorOptions.PerAddressPerHour), 0)]
    [InlineData(nameof(ClientErrorOptions.TotalPerMinute), 0)]
    [InlineData(nameof(ClientErrorOptions.LinesPerErrorPerHour), 0)]
    [InlineData(nameof(ClientErrorOptions.DistinctPerHour), 0)]
    [InlineData(nameof(ClientErrorOptions.DistinctPerAddressPerHour), 0)]
    [InlineData(nameof(ClientErrorOptions.ReservedPerHour), 0)]
    [InlineData(nameof(ClientErrorOptions.DistinctPerAddressPerHour), 200)] // one address could use up all the room
    public void An_unusable_limit_stops_the_start(string setting, int value)
    {
        new AnalyticsOptions().EnsureValid();
        var options = new AnalyticsOptions();
        typeof(ClientErrorOptions).GetProperty(setting)!.SetValue(options.ClientErrors, value);

        Assert.Throws<InvalidOperationException>(options.EnsureValid);
    }

    private static ReportedFault Fault(string whole, string address = "one") => new(address, "search", whole);

    private static ClientErrorLogQuota Quota(IClock clock, int lines = 5, int distinct = 200, int perAddress = 10,
        int reserved = 50) => new(new AnalyticsOptions
        {
            ClientErrors = new()
            {
                LinesPerErrorPerHour = lines, DistinctPerHour = distinct, DistinctPerAddressPerHour = perAddress,
                ReservedPerHour = reserved
            }
        }, clock);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "infra", "db", "migrations")))
            directory = directory.Parent!;
        return directory.FullName;
    }

    private sealed class SettableClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 24, 6, 0, 0, TimeSpan.Zero);
    }
}
