using System.Data.Common;
using System.Globalization;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// <c>Search:Availability</c> (ST-040 slice 2): how far ahead the open-now filter's periods reach, how many branches
/// one refresh job writes, and when rows running out are warned about. Provisional values.
/// </summary>
public sealed class BranchAvailabilityOptions
{
    public const string Section = "Search:Availability";

    /// <summary>How many days of open periods a row holds: a missed daily refresh still leaves a week.</summary>
    public int PeriodDays { get; set; } = 8;

    /// <summary>Branches per refresh job, each job in its own transaction (CS-45, CS-47).</summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>The refresh warns when rows run out within this many days: it hasn't run for a while.</summary>
    public int WarnWithinDays { get; set; } = 2;

    public void EnsureValid()
    {
        if (BatchSize <= 0) throw new InvalidOperationException($"{Section}:BatchSize must be greater than 0.");
        if (WarnWithinDays <= 0)
            throw new InvalidOperationException($"{Section}:WarnWithinDays must be greater than 0.");
        if (PeriodDays <= WarnWithinDays)
            throw new InvalidOperationException($"{Section}:PeriodDays must be greater than WarnWithinDays.");
    }
}

/// <summary>
/// Writes <c>search.branch_availability</c> rows from the Provider module's rule (ST-040 slice 2). Writers order
/// themselves by the row lock, as the indexer does (07 SD-7): lock the rows first (a placeholder for a branch without
/// one), in ascending branch id order (CS-45), then read the source, then write; a later writer reads the later state
/// (CS-46). A branch the source no longer lists is not public: its row is deleted.
/// </summary>
public sealed class BranchAvailabilityWriter(IBranchAvailabilitySource source, BranchAvailabilityOptions options)
{
    private const string LockSql = """
        INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, computed_at)
        SELECT branch_id, '{}', @now, @now - interval '1 millisecond' FROM unnest(@branchIds) AS ids(branch_id)
        ON CONFLICT (branch_id) DO NOTHING;

        SELECT branch_id FROM search.branch_availability WHERE branch_id = ANY(@branchIds)
        ORDER BY branch_id FOR UPDATE;
        """;

    // Patterns first, in their own order (the unique index's), so two writers adding the same new patterns can't
    // wait on each other's in opposite orders (CS-45); every writer takes the branch rows, then patterns, then
    // documents. A pattern nobody uses is harmless: patterns never change and are never deleted (design §12).
    private const string WriteSql = """
        INSERT INTO search.hours_patterns (weekly_open_minutes)
        SELECT DISTINCT minutes::int4multirange FROM unnest(@weeklyOpenMinutes) AS patterns(minutes)
        WHERE minutes IS NOT NULL ORDER BY 1
        ON CONFLICT (weekly_open_minutes) DO NOTHING;

        DELETE FROM search.branch_availability
        WHERE branch_id = ANY(@branchIds) AND NOT branch_id = ANY(@publicIds);

        INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, hours_pattern_id,
          hours_override_dates, live_available_until, computed_at)
        SELECT rows.branch_id, rows.periods::tstzmultirange, @until, pattern.id, rows.override_dates::datemultirange,
               rows.live_available_until, @now
        FROM unnest(@publicIds, @periods, @weeklyOpenMinutes, @overrideDates, @liveAvailableUntil)
          AS rows(branch_id, periods, minutes, override_dates, live_available_until)
        LEFT JOIN search.hours_patterns AS pattern ON pattern.weekly_open_minutes = rows.minutes::int4multirange
        ON CONFLICT (branch_id) DO UPDATE SET
          open_periods = excluded.open_periods, periods_until = excluded.periods_until,
          hours_pattern_id = excluded.hours_pattern_id, hours_override_dates = excluded.hours_override_dates,
          live_available_until = excluded.live_available_until, computed_at = excluded.computed_at;

        -- Only documents whose values changed: a day without a provider change writes none (design §11).
        UPDATE search.search_documents AS document SET
          hours_pattern_id = source.hours_pattern_id, hours_override_dates = source.hours_override_dates,
          live_available_until = source.live_available_until
        FROM (SELECT ids.branch_id, availability.hours_pattern_id, availability.hours_override_dates,
                     availability.live_available_until
              FROM unnest(@branchIds) AS ids(branch_id)
              LEFT JOIN search.branch_availability AS availability ON availability.branch_id = ids.branch_id) AS source
        WHERE document.branch_id = source.branch_id
          AND (document.hours_pattern_id, document.hours_override_dates, document.live_available_until)
            IS DISTINCT FROM (source.hours_pattern_id, source.hours_override_dates, source.live_available_until);
        """;

    /// <summary>Rewrites these branches' rows as of <paramref name="now"/>, in the caller's transaction.</summary>
    public async Task WriteAsync(IReadOnlyCollection<Guid> branchIds, DateTimeOffset now, DbTransaction transaction,
        CancellationToken ct)
    {
        var connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended.");
        var ids = branchIds.Distinct().Order(UuidOrder.Instance).ToArray();
        await connection.ExecuteAsync(new CommandDefinition(LockSql, new { branchIds = ids, now }, transaction,
            cancellationToken: ct));

        var until = now.AddDays(options.PeriodDays);
        var availability = await source.ReadAsync(ids, now, until, transaction, ct);
        await connection.ExecuteAsync(new CommandDefinition(WriteSql, new
        {
            branchIds = ids,
            publicIds = availability.Select(branch => branch.BranchId).ToArray(),
            periods = availability.Select(branch => MultirangeText(branch.OpenPeriods)).ToArray(),
            weeklyOpenMinutes = availability.Select(branch => WeekMinutesText(branch.WeeklyOpenMinutes)).ToArray(),
            overrideDates = availability.Select(branch => DatesText(branch.SpecialDates)).ToArray(),
            liveAvailableUntil = availability.Select(branch => branch.LiveAvailableUntil).ToArray(),
            now,
            until
        }, transaction, cancellationToken: ct));
    }

    /// <summary>
    /// An <c>int4multirange</c> literal of a week's open minutes, <c>{[start,end),…}</c>; null for none (hours not
    /// provided or a closed business): such a branch has no pattern and is never open.
    /// </summary>
    internal static string? WeekMinutesText(IReadOnlyList<WeekMinutes>? minutes) =>
        minutes is null || minutes.Count == 0
            ? null
            : "{" + string.Join(",", minutes.Select(range => string.Create(CultureInfo.InvariantCulture,
                $"[{range.Start},{range.End})"))) + "}";

    /// <summary>
    /// A <c>datemultirange</c> literal of special-hours dates, each span's last date included; null for none, as on
    /// nearly every branch.
    /// </summary>
    internal static string? DatesText(IReadOnlyList<DateSpan> dates) =>
        dates.Count == 0
            ? null
            : "{" + string.Join(",", dates.Select(span => string.Create(CultureInfo.InvariantCulture,
                $"[{span.From:yyyy-MM-dd},{span.To.AddDays(1):yyyy-MM-dd})"))) + "}";

    /// <summary>
    /// A <c>tstzmultirange</c> literal: <c>{["start","end"),…}</c>, each start included and end excluded.
    /// </summary>
    internal static string MultirangeText(IReadOnlyList<TimeRange> periods) =>
        "{" + string.Join(",", periods.Select(period => string.Create(CultureInfo.InvariantCulture,
            $"[\"{period.Start.UtcDateTime:O}\",\"{period.End.UtcDateTime:O}\")"))) + "}";
}

/// <summary>
/// A refresh batch: the public branches after <see cref="AfterId"/> (the first batch of a run: none).
/// </summary>
public sealed record BranchAvailabilityRefreshPayload(Guid AfterId);

/// <summary>
/// The daily refresh of the open-now filter's rows (ST-040 slice 2): every public branch's periods are rewritten for
/// the next <see cref="BranchAvailabilityOptions.PeriodDays"/> days, and rows of branches no longer public are
/// deleted, one batch per job, each committed on its own; the job queues the next batch, so a crash resumes there.
/// Until ST-050..053 publish the branch, live-status and business events, this is the only writer: a change reaches
/// the filter within a day. The first batch warns when rows run out soon: the refresh hasn't run for a while, and
/// past <c>periods_until</c> a branch reads as closed.
/// </summary>
public sealed class BranchAvailabilityRefreshJob(
    IBranchAvailabilitySource source, BranchAvailabilityWriter writer, JobScheduler jobs,
    BranchAvailabilityDependencies dependencies) : IJobHandler
{
    public const string JobTypeName = "search.branch-availability-refresh";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    /// <summary>
    /// The batch's rows of branches no longer public. The writer gets them with the public ones, so it deletes them
    /// and clears their documents' copies under the same row locks: otherwise those documents would keep passing the
    /// filters, and the probe would count cards that hydration drops (architect review of 8ca0439).
    /// </summary>
    private const string LeavingBranchIdsSql = """
        SELECT branch_id FROM search.branch_availability
        WHERE branch_id > @afterId AND (@batchEnd::uuid IS NULL OR branch_id <= @batchEnd::uuid)
          AND NOT branch_id = ANY(@publicIds)
        """;

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var batch = job.PayloadAs<BranchAvailabilityRefreshPayload>();
        var now = dependencies.Clock.UtcNow;
        if (batch.AfterId == Guid.Empty) await WarnOfRowsRunningOutAsync(job, now, ct);

        var options = dependencies.Options;
        var publicIds = await source.ListPublicBranchIdsAsync(batch.AfterId, options.BatchSize, job.Transaction, ct);
        Guid? batchEnd = publicIds.Count == options.BatchSize ? publicIds[^1] : null;
        var leavingIds = await job.Connection.QueryAsync<Guid>(new CommandDefinition(LeavingBranchIdsSql,
            new { batch.AfterId, batchEnd, publicIds = publicIds.ToArray() }, job.Transaction, cancellationToken: ct));
        await writer.WriteAsync([.. publicIds, .. leavingIds], now, job.Transaction, ct);

        if (batchEnd is null) return;
        await jobs.EnqueueAsync(job.Connection, job.Transaction,
            new NewJob(JobTypeName, new BranchAvailabilityRefreshPayload(batchEnd.Value),
                CorrelationId: job.CorrelationId), ct);
    }

    private async Task WarnOfRowsRunningOutAsync(JobExecution job, DateTimeOffset now, CancellationToken ct)
    {
        // A row written with PeriodDays runs out within WarnWithinDays once it is this old. Counting by age leaves out
        // the indexer's placeholders for new branches (written now, never open), which no refresh has missed.
        var options = dependencies.Options;
        var computedBefore = now.AddDays(options.WarnWithinDays - options.PeriodDays);
        var runningOut = await job.Connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM search.branch_availability WHERE computed_at < @computedBefore",
            new { computedBefore }, job.Transaction, cancellationToken: ct));
        if (runningOut > 0)
            dependencies.Logger.LogWarning(
                "As this refresh starts, {Count} branches' open hours for the open-now filter run out within {Days} "
                + "days: the refresh has not run for a while. Past then they read as closed", runningOut,
                options.WarnWithinDays);
    }
}

/// <summary>What the refresh job uses besides the source, the writer and the scheduler.</summary>
public sealed record BranchAvailabilityDependencies(
    BranchAvailabilityOptions Options, IClock Clock, ILogger<BranchAvailabilityRefreshJob> Logger);
