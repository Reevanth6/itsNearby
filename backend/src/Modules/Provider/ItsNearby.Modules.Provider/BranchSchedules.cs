using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A weekly interval as its editor reads it: "HH:mm" in Asia/Kolkata, "24:00" for the end of a day.</summary>
public sealed record RegularHoursDto(string ScheduleKind, int DayOfWeek, string OpensAt, string ClosesAt);

/// <summary>A special-hours row from today on, with the id its delete names (API-40.11).</summary>
public sealed record ProviderSpecialHoursDto(Guid Id, DateOnly DateFrom, DateOnly DateTo, string Kind,
    string? OpensAt, string? ClosesAt, string? Note);

/// <summary>The branch's live status as its editor reads it (01 §4.7); current until it expires.</summary>
public sealed record BranchLiveStatusDto(string Status, DateTimeOffset SetAt, DateTimeOffset ExpiresAt,
    bool IsCurrent);

/// <summary>
/// What the hours, special-hours and live-status editors start from (ST-053 §14, architect F8), with the live-status
/// tag a queued change sends back (ST-054 design §9.2 item 2).
/// </summary>
public sealed record BranchSchedule(IReadOnlyList<RegularHoursDto> RegularHours,
    IReadOnlyList<ProviderSpecialHoursDto> SpecialHours, BranchLiveStatusDto? LiveStatus, string LiveStatusTag);

/// <summary>
/// API-40.7's read of a branch's hours, special hours and live status, in one round trip (ST-053 design §14,
/// architect F8). Special hours start today in Asia/Kolkata: a past row is history, not something to edit. The live
/// status follows the profile's rule (<see cref="ProfileBuilder.LiveStatus"/>): none for a listing nobody manages
/// (D037), though its tag is the raw row's; <c>set_by</c> and the note are never read. Times are read as
/// <c>interval</c>, which holds 24:00.
/// </summary>
public static class BranchSchedules
{
    private const string ScheduleSql = """
        SELECT schedule_kind AS scheduleKind, day_of_week::int AS dayOfWeek, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt
        FROM provider.branch_hours WHERE branch_id = @branchId
        ORDER BY array_position(ARRAY['OPENING', 'SERVICE', 'EMERGENCY'], schedule_kind), day_of_week, opens_at;

        SELECT id, date_from AS dateFrom, date_to AS dateTo, kind, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt, note
        FROM provider.branch_special_hours WHERE branch_id = @branchId AND date_to >= @today::date
        ORDER BY date_from, date_to, opens_at, id;

        SELECT live.status, live.set_at AS setAt, live.expires_at AS expiresAt,
               business.management_status AS managementStatus
        FROM provider.branch_live_status live
        JOIN provider.branches branch ON branch.id = live.branch_id
        JOIN provider.businesses business ON business.id = branch.business_id
        WHERE live.branch_id = @branchId;
        """;

    public static async Task<BranchSchedule> ReadAsync(NpgsqlConnection connection, Guid branchId,
        DateTimeOffset now, CancellationToken ct)
    {
        var today = OpeningHours.LocalDate(now).ToDateTime(TimeOnly.MinValue);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(ScheduleSql,
            new { branchId, today }, cancellationToken: ct));
        var regular = (await results.ReadAsync<WeeklyHoursRow>())
            .Select(row => new RegularHoursDto(row.ScheduleKind, row.DayOfWeek, ProfileBuilder.HoursText(row.OpensAt),
                ProfileBuilder.HoursText(row.ClosesAt)))
            .ToList();
        var special = (await results.ReadAsync<SpecialHoursEditRow>()).Select(row => row.ToDto()).ToList();
        var liveStatus = await results.ReadSingleOrDefaultAsync<LiveStatusEditRow>();
        return new BranchSchedule(regular, special, LiveStatusOf(liveStatus, now),
            LiveStatusTags.Of(branchId, liveStatus?.SetAt));
    }

    private static BranchLiveStatusDto? LiveStatusOf(LiveStatusEditRow? row, DateTimeOffset now)
    {
        if (row is null) return null;
        var status = ProfileBuilder.LiveStatus(
            new LiveStatusRow { Status = row.Status, SetAt = row.SetAt, ExpiresAt = row.ExpiresAt },
            row.ManagementStatus, now);
        return status is null
            ? null
            : new BranchLiveStatusDto(status.Status, status.SetAt, status.ExpiresAt, status.IsCurrent);
    }

    private sealed record SpecialHoursEditRow
    {
        public Guid Id { get; init; }
        public DateOnly DateFrom { get; init; }
        public DateOnly DateTo { get; init; }
        public required string Kind { get; init; }
        public TimeSpan? OpensAt { get; init; }
        public TimeSpan? ClosesAt { get; init; }
        public string? Note { get; init; }

        public ProviderSpecialHoursDto ToDto() => new(Id, DateFrom, DateTo, Kind, TextOf(OpensAt), TextOf(ClosesAt),
            Note);

        private static string? TextOf(TimeSpan? time) => time is { } value ? ProfileBuilder.HoursText(value) : null;
    }

    private sealed record LiveStatusEditRow
    {
        public required string Status { get; init; }
        public DateTime SetAt { get; init; }
        public DateTime ExpiresAt { get; init; }
        public required string ManagementStatus { get; init; }
    }
}
