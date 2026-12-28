using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-054 design §9.2 items 3 and 4: the phone's schedule read (<c>GET /v1/provider/branches/{id}/schedule</c>) carries
/// API-40.7's schedule, version and live-status tag, open now and when "Until closing" would end, and never an
/// address or a point (security review ST-054 S-4); the live-status options read carries API-40.12's choices.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchScheduleApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    [Fact]
    public async Task The_schedule_read_holds_only_its_allowlisted_fields_and_the_branch_version_as_etag()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        await AddHoursAsync(ready.BranchId, "OPENING", 1, "09:00", "18:00");

        var response = await ScheduleAsync(host, ready.Owner.Token, ready.BranchId);
        var schedule = await OkAsync(response);

        Assert.Equal(["branchId", "isOpenNow", "liveStatus", "liveStatusTag", "name", "nameKn", "regularHours",
            "specialHours", "untilClosingEndsAt", "version"], NamesOf(schedule).Order());
        Assert.Equal(ready.BranchId, schedule.GetProperty("branchId").GetGuid());
        Assert.Equal($"\"{await BranchVersionAsync(ready.BranchId)}\"", response.Headers.ETag?.ToString());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("09:00", schedule.GetProperty("regularHours")[0].GetProperty("opensAt").GetString());
        var names = AllNamesOf(schedule);
        Assert.All(names, name => Assert.DoesNotContain(name, Forbidden));
        Assert.DoesNotContain(names, name => name.Contains("address", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task While_open_it_says_so_and_until_closing_ends_when_a_set_would()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India);
        var closes = now.Hour >= 21 ? "24:00" : $"{now.Hour + 2:D2}:00";
        await AddHoursAsync(ready.BranchId, "OPENING", IsoDay(now.DayOfWeek), "00:00", closes);

        var schedule = await OkAsync(await ScheduleAsync(host, ready.Owner.Token, ready.BranchId));
        var set = await OkAsync(await SetLiveAsync(host, ready.Owner.Token, ready.BranchId,
            new { status = "BUSY", until = "CLOSING" }));

        Assert.True(schedule.GetProperty("isOpenNow").GetBoolean());
        Assert.Equal(set.GetProperty("expiresAt").GetDateTimeOffset(),
            schedule.GetProperty("untilClosingEndsAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Until_closing_ends_at_the_longest_status_when_the_branch_is_open_longer()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        for (var day = 1; day <= 7; day++) await AddHoursAsync(ready.BranchId, "OPENING", day, "00:00", "24:00");

        var schedule = await OkAsync(await ScheduleAsync(host, ready.Owner.Token, ready.BranchId));

        Assert.InRange(schedule.GetProperty("untilClosingEndsAt").GetDateTimeOffset() - DateTimeOffset.UtcNow,
            TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1), TimeSpan.FromHours(24));
    }

    [Fact]
    public async Task Closed_now_or_without_hours_until_closing_cannot_be_chosen()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);

        var noHours = await OkAsync(await ScheduleAsync(host, ready.Owner.Token, ready.BranchId));
        var threeDaysOn = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India).AddDays(3).DayOfWeek;
        await AddHoursAsync(ready.BranchId, "OPENING", IsoDay(threeDaysOn), "09:00", "10:00");
        var closedNow = await OkAsync(await ScheduleAsync(host, ready.Owner.Token, ready.BranchId));

        Assert.Equal(JsonValueKind.Null, noHours.GetProperty("isOpenNow").ValueKind);
        Assert.Equal(JsonValueKind.Null, noHours.GetProperty("untilClosingEndsAt").ValueKind);
        Assert.False(closedNow.GetProperty("isOpenNow").GetBoolean());
        Assert.Equal(JsonValueKind.Null, closedNow.GetProperty("untilClosingEndsAt").ValueKind);
    }

    [Fact]
    public async Task A_temporarily_closed_business_is_not_open_and_offers_no_until_closing()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        for (var day = 1; day <= 7; day++) await AddHoursAsync(ready.BranchId, "OPENING", day, "00:00", "24:00");
        await ExecuteAsync("UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED' WHERE id = @id",
            ready.BusinessId);

        var schedule = await OkAsync(await ScheduleAsync(host, ready.Owner.Token, ready.BranchId));

        Assert.False(schedule.GetProperty("isOpenNow").GetBoolean());
        Assert.Equal(JsonValueKind.Null, schedule.GetProperty("untilClosingEndsAt").ValueKind);
    }

    [Fact]
    public async Task The_branch_manager_reads_it_and_every_outsider_gets_the_same_404()
    {
        await using var host = Host();
        var ready = await ManagedBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);

        Assert.Equal(HttpStatusCode.OK, (await ScheduleAsync(host, manager.Token, ready.BranchId)).StatusCode);
        foreach (var outsider in await OutsidersAsync(host, ready))
            await AssertNotFoundAsync(await ScheduleAsync(host, outsider, ready.BranchId), "No such branch.");
        await AssertNotFoundAsync(await ScheduleAsync(host, ready.Owner.Token, Guid.CreateVersion7()),
            "No such branch.");
    }

    [Fact]
    public async Task The_live_status_options_are_the_configured_choices()
    {
        await using var host = Host(new Dictionary<string, string?>
        {
            ["Provider:LiveStatus:DurationsHours:0"] = "1",
            ["Provider:LiveStatus:DurationsHours:1"] = "3",
            ["Provider:LiveStatus:DurationsHours:2"] = "6",
            ["Provider:LiveStatusQueue:AskAfterMinutes"] = "20"
        });
        var user = await host.SignInAsUserAsync();

        var response = await host.SendAsync(HttpMethod.Get, "/v1/provider/live-status-options", user.Token);
        var options = await OkAsync(response);

        Assert.Equal("{\"durationsHours\":[1,3,6],\"defaultHours\":1,\"maxHours\":24,\"isUntilClosingOffered\":true,"
            + "\"queuedChangeAskAfterMinutes\":20}", options.GetRawText());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task The_shipped_options_are_the_owners()
    {
        await using var host = Host();
        var user = await host.SignInAsUserAsync();

        var options = await OkAsync(await host.SendAsync(HttpMethod.Get, "/v1/provider/live-status-options",
            user.Token));

        // DEC-072 item 1 (BUG-041).
        Assert.Equal("{\"durationsHours\":[1,2,4,8,12,24],\"defaultHours\":4,\"maxHours\":24,"
            + "\"isUntilClosingOffered\":true,\"queuedChangeAskAfterMinutes\":15}", options.GetRawText());
    }

    /// <summary>Security S-4, LOC-05: what the phone must never receive in this read.</summary>
    private static readonly string[] Forbidden =
        ["privateAddress", "publicLocation", "lat", "lon", "latitude", "longitude", "pincode", "point", "geohash7"];

    /// <summary>Every property name at any depth.</summary>
    private static List<string> AllNamesOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .SelectMany(property => AllNamesOf(property.Value).Prepend(property.Name)).ToList(),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(AllNamesOf).ToList(),
        _ => []
    };

    private static Task<HttpResponseMessage> ScheduleAsync(ProviderApiTestHost host, string token, Guid branchId) =>
        host.SendAsync(HttpMethod.Get, $"{Branches}/{branchId}/schedule", token);

    /// <summary>03 §3.2's ISO day: 1 is Monday, 7 Sunday.</summary>
    private static int IsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
}
