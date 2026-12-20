using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// "Until closing" (DEC-054 item 2, 01 §4.7): the end of the open period the branch is in now, by 01 §4.6's order
/// (special hours over weekly hours, an overnight interval into the next day, touching periods as one), capped at
/// <c>MaxHours</c>. "Now" is the database's <c>now()</c>, the moment the status's own times are taken from, so the
/// period and the stored times agree (architect F4).
/// </summary>
public static class LiveStatusClosing
{
    // Within the cap, a period can reach at most into tomorrow; yesterday's overnight hours can still be open now.
    private const string HoursSql = """
        SELECT now();

        SELECT schedule_kind AS scheduleKind, day_of_week::int AS dayOfWeek, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt
        FROM provider.branch_hours WHERE branch_id = @branchId;

        SELECT date_from AS dateFrom, date_to AS dateTo, kind, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt
        FROM provider.branch_special_hours
        WHERE branch_id = @branchId
          AND date_to >= (now() AT TIME ZONE 'Asia/Kolkata')::date - 1
          AND date_from <= (now() AT TIME ZONE 'Asia/Kolkata')::date + 1;
        """;

    /// <summary>
    /// When the branch's current open period ends (UTC), within the cap; null when it isn't open now.
    /// </summary>
    public static async Task<DateTimeOffset?> EndOfOpenPeriodAsync(BranchWrite write, int maxHours,
        CancellationToken ct)
    {
        var (now, hours) = await ReadHoursAsync(write.Connection, write.Transaction, write.BranchId, ct);
        return EndOfOpenPeriod(hours, now, maxHours);
    }

    /// <summary>
    /// The database's <c>now()</c> and the branch's hours around it: enough to tell whether it is open now and when
    /// that period ends within the cap (the phone's schedule read uses it too, ST-054 design §9.2 item 4).
    /// </summary>
    public static async Task<(DateTimeOffset Now, OpeningHours Hours)> ReadHoursAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid branchId, CancellationToken ct)
    {
        await using var rows = await connection.QueryMultipleAsync(new CommandDefinition(HoursSql,
            new { branchId }, transaction, cancellationToken: ct));
        var now = new DateTimeOffset(DateTime.SpecifyKind(await rows.ReadSingleAsync<DateTime>(), DateTimeKind.Utc));
        var weekly = (await rows.ReadAsync<WeeklyRow>())
            .Select(row => new WeeklyInterval(row.ScheduleKind, row.DayOfWeek, row.OpensAt, row.ClosesAt)).ToList();
        var special = (await rows.ReadAsync<SpecialRow>())
            .Select(row => new SpecialDay(row.DateFrom, row.DateTo, row.Kind, row.OpensAt, row.ClosesAt)).ToList();
        return (now, new OpeningHours(weekly, special));
    }

    /// <summary>
    /// The end of the period that holds <paramref name="now"/>, cut at <paramref name="maxHours"/> from now; null
    /// when none does, or the branch has no weekly hours (hours not provided are never open, 01 §4.6).
    /// </summary>
    public static DateTimeOffset? EndOfOpenPeriod(OpeningHours hours, DateTimeOffset now, int maxHours)
    {
        var periods = hours.PeriodsBetween(now, now.AddHours(maxHours), isBusinessClosed: false);
        // The periods are cut to the window, so one that holds now starts exactly at now.
        return periods.Count > 0 && periods[0].Start == now ? periods[0].End.ToUniversalTime() : null;
    }

    private sealed record WeeklyRow
    {
        public required string ScheduleKind { get; init; }
        public int DayOfWeek { get; init; }
        public TimeSpan OpensAt { get; init; }
        public TimeSpan ClosesAt { get; init; }
    }

    private sealed record SpecialRow
    {
        public DateOnly DateFrom { get; init; }
        public DateOnly DateTo { get; init; }
        public required string Kind { get; init; }
        public TimeSpan? OpensAt { get; init; }
        public TimeSpan? ClosesAt { get; init; }
    }
}
