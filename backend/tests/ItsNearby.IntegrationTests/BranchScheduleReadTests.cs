using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a1: API-40.7 GET carries what the hours, special-hours and live-status editors start from (design
/// §14, architect F8): the weekly hours in the profile's order, the special hours from today in Asia/Kolkata with
/// their ids, and the live status without its note or who set it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchScheduleReadTests(PostgresFixture database) : ProviderDashboardTestBase(database)
{
    [Fact]
    public async Task The_weekly_hours_come_by_kind_day_and_time_with_24_00_for_the_end_of_a_day()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await AddHoursAsync(ready.BranchId, "EMERGENCY", 1, "20:00", "23:00");
        await AddHoursAsync(ready.BranchId, "OPENING", 2, "09:00", "24:00");
        await AddHoursAsync(ready.BranchId, "OPENING", 1, "16:00", "20:00");
        await AddHoursAsync(ready.BranchId, "OPENING", 1, "09:00", "13:00");

        var branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        var regular = branch.GetProperty("regularHours").EnumerateArray().ToList();

        Assert.Equal(["closesAt", "dayOfWeek", "opensAt", "scheduleKind"], NamesOf(regular[0]));
        Assert.Equal(
        [
            ("OPENING", 1, "09:00", "13:00"), ("OPENING", 1, "16:00", "20:00"), ("OPENING", 2, "09:00", "24:00"),
            ("EMERGENCY", 1, "20:00", "23:00")
        ], regular.Select(row => (row.GetProperty("scheduleKind").GetString(), row.GetProperty("dayOfWeek").GetInt32(),
            row.GetProperty("opensAt").GetString(), row.GetProperty("closesAt").GetString())));
    }

    [Fact]
    public async Task Special_hours_start_today_in_india_and_carry_their_ids()
    {
        // 03 §2: business-local dates. A row that ended yesterday is history; one running today is still editable.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        await AddSpecialHoursAsync(ready.BranchId, today.AddDays(-3), today.AddDays(-1), "CLOSED");
        var later = await AddSpecialHoursAsync(ready.BranchId, today.AddDays(10), today.AddDays(10), "SPECIAL_HOURS");
        var running = await AddSpecialHoursAsync(ready.BranchId, today.AddDays(-1), today, "CLOSED", "Festival");

        var special = (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("specialHours")
            .EnumerateArray().ToList();

        Assert.Equal([running, later], special.Select(row => row.GetProperty("id").GetGuid()));
        Assert.Equal(["closesAt", "dateFrom", "dateTo", "id", "kind", "note", "opensAt"], NamesOf(special[0]));
        Assert.Equal((today.AddDays(-1).ToString("yyyy-MM-dd"), today.ToString("yyyy-MM-dd"), "CLOSED", "Festival"),
            (special[0].GetProperty("dateFrom").GetString(), special[0].GetProperty("dateTo").GetString(),
                special[0].GetProperty("kind").GetString(), special[0].GetProperty("note").GetString()));
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null),
            (special[0].GetProperty("opensAt").ValueKind, special[0].GetProperty("closesAt").ValueKind));
        Assert.Equal(("10:00", "14:00"),
            (special[1].GetProperty("opensAt").GetString(), special[1].GetProperty("closesAt").GetString()));
    }

    [Fact]
    public async Task The_live_status_is_read_without_its_note_or_who_set_it()
    {
        // 01 §4.7, INV-06: current until it expires; set_by and the note are never read (security review ST-040).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        var none = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        await SetLiveStatusAsync(ready.BranchId, "UNAVAILABLE", setMinutesAgo: 5, endsInMinutes: 55);
        var current = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        await SetLiveStatusAsync(ready.BranchId, "AVAILABLE", setMinutesAgo: 120, endsInMinutes: -60);
        var expired = await ReadAsync(host, ready.Owner.Token, ready.BranchId);

        Assert.Equal(JsonValueKind.Null, none.GetProperty("liveStatus").ValueKind);
        var liveStatus = current.GetProperty("liveStatus");
        Assert.Equal(["expiresAt", "isCurrent", "setAt", "status"], NamesOf(liveStatus));
        Assert.Equal(("UNAVAILABLE", true), (liveStatus.GetProperty("status").GetString(),
            liveStatus.GetProperty("isCurrent").GetBoolean()));
        Assert.True(liveStatus.GetProperty("expiresAt").GetDateTimeOffset()
                    - liveStatus.GetProperty("setAt").GetDateTimeOffset() == TimeSpan.FromHours(1));
        Assert.False(expired.GetProperty("liveStatus").GetProperty("isCurrent").GetBoolean());
        Assert.DoesNotContain("9845012345", current.GetRawText());
    }

    [Fact]
    public async Task A_listing_nobody_manages_reads_no_live_status()
    {
        // D037, ProfileBuilder.LiveStatus: the same rule as the profile and the list.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "UNMANAGED");
        await SetLiveStatusAsync(ready.BranchId, "BUSY", setMinutesAgo: 5, endsInMinutes: 55);

        var branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId);

        Assert.Equal(JsonValueKind.Null, branch.GetProperty("liveStatus").ValueKind);
    }

    [Fact]
    public async Task A_branch_without_hours_reads_empty_lists()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId);

        Assert.Empty(branch.GetProperty("regularHours").EnumerateArray());
        Assert.Empty(branch.GetProperty("specialHours").EnumerateArray());
    }
}
