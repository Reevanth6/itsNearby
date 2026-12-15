using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040 slice 2: the daily refresh of <c>search.branch_availability</c> from the Provider module's rule, over slice
/// 1's profile seed (Monday 2026-12-14, 12:00 in Bengaluru). It writes every public branch's open periods for 8 days
/// and its live status, deletes the rows of branches no longer public, goes batch by batch, warns when rows run out,
/// and orders itself against another writer by the row lock (CS-46, CS-48).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchAvailabilityRefreshTests(PostgresFixture database) : IAsyncLifetime
{
    private readonly TestClock clock = ClockAt(Now);
    private readonly RecordingLogger logger = new();

    public async Task InitializeAsync()
    {
        // The search API tests leave their own public branches behind (SearchApiTestBase replaces them on its next
        // seed): only the profile seed's branches are public here.
        await ExecuteAsync("""
            DELETE FROM search.branch_availability;
            DELETE FROM platform.jobs WHERE type = @type;
            DELETE FROM provider.branches WHERE business_id IN
              (SELECT id FROM provider.businesses WHERE slug LIKE 'search-seed-%');
            DELETE FROM provider.businesses WHERE slug LIKE 'search-seed-%';
            """, new { type = BranchAvailabilityRefreshJob.JobTypeName });
        await WriteAsync(database.DataSource);
    }

    public async Task DisposeAsync()
    {
        await ExecuteAsync("DELETE FROM search.search_documents WHERE branch_id = @hidden::uuid",
            new { hidden = HiddenBranch });
        await ExecuteAsync("DELETE FROM search.branch_availability");
        await DeleteAsync(database.DataSource);
    }

    [Fact]
    public async Task The_refresh_writes_each_public_branchs_week_and_deletes_the_rest()
    {
        // 01 §4.6: the storefront opens 09:00–21:00 and its AVAILABLE status runs to 15:00; the service area is open
        // all day; the temporarily closed business is never open and shows no live status. A row for a hidden branch
        // and one for a branch that no longer exists go.
        await WriteRowAsync(Guid.Parse(HiddenBranch));
        await WriteRowAsync(Guid.CreateVersion7());

        await RunAsync(Guid.Empty);

        var rows = await RowsAsync();
        Assert.Equal(new[] { Storefront, ServiceAreaOnly, BranchOfClosed }.Select(Guid.Parse).Order(),
            rows.Keys.Order());
        Assert.True(await IsOpenAtAsync(Storefront, Now));
        Assert.False(await IsOpenAtAsync(Storefront, Now.AddHours(10))); // 21:30
        Assert.True(await IsOpenAtAsync(Storefront, Now.AddDays(7)));
        Assert.False(await IsOpenAtAsync(Storefront, Now.AddDays(9))); // past the 8 days: reads as closed
        Assert.True(await IsOpenAtAsync(ServiceAreaOnly, Now.AddHours(13))); // 01:00 the next night
        Assert.False(await IsOpenAtAsync(BranchOfClosed, Now));
        Assert.Equal(Now.AddHours(3), rows[Guid.Parse(Storefront)].LiveAvailableUntil);
        Assert.Null(rows[Guid.Parse(BranchOfClosed)].LiveAvailableUntil);
        Assert.Equal(Now.AddDays(8), rows[Guid.Parse(Storefront)].PeriodsUntil);
    }

    [Fact]
    public async Task The_refresh_gives_each_branch_its_weekly_pattern_by_the_same_rule()
    {
        // Design §11: the pattern holds the request's minute exactly when OpeningHours says open on a day without
        // special hours (Monday 12:00 and 21:30); a closed business has no pattern, so it is never open (01 §4.6).
        await RunAsync(Guid.Empty);

        var rows = await RowsAsync();
        Assert.True(await PatternHoldsAsync(Storefront, Now));
        Assert.False(await PatternHoldsAsync(Storefront, Now.AddHours(10)));
        Assert.True(await PatternHoldsAsync(ServiceAreaOnly, Now.AddHours(13)));
        Assert.Null(rows[Guid.Parse(BranchOfClosed)].HoursPatternId);
        Assert.Null(rows[Guid.Parse(Storefront)].HoursOverrideDates);
    }

    [Fact]
    public async Task The_refresh_clears_the_copies_of_a_branch_no_longer_public()
    {
        // Design §11 (architect review of 8ca0439): the refresh finds a row of a hidden branch, deletes it and takes
        // its documents out of the filters, so the probe doesn't count cards that hydration drops.
        await WriteRowAsync(Guid.Parse(HiddenBranch));
        await ExecuteAsync("""
            INSERT INTO search.search_documents (id, doc_kind, branch_id, business_id, category_ids, location_type,
              public_point, title, tsv, trigram_text, is_verified_provider, management_status, operational_status,
              is_searchable, source_version, hours_override_dates, live_available_until)
            VALUES (@id, 'BRANCH', @hidden::uuid, @business::uuid, '{}', 'STOREFRONT',
              ST_MakePoint(77.6, 12.9)::geography, 'Hidden branch', ''::tsvector, 'hidden branch', false, 'MANAGED',
              'ACTIVE', true, 1, '{[2026-12-14,2026-12-15)}', @until)
            """,
            new
            {
                id = Guid.CreateVersion7(),
                hidden = HiddenBranch,
                business = MainBusiness,
                until = Now.AddHours(1)
            });

        await RunAsync(Guid.Empty);

        var copies = (await QueryAsync<(string? OverrideDates, DateTimeOffset? LiveAvailableUntil)>("""
            SELECT hours_override_dates::text, live_available_until FROM search.search_documents
            WHERE branch_id = @hidden::uuid
            """, new { hidden = HiddenBranch })).Single();
        Assert.Equal((null, null), copies);
        Assert.DoesNotContain(Guid.Parse(HiddenBranch), (await RowsAsync()).Keys);
    }

    [Fact]
    public async Task The_branch_batch_keeps_no_row_of_a_branch_that_is_not_public()
    {
        // LOC-05, ARC-02.3: only the first statement reads provider.v_public_branches; the hours, special hours,
        // live status and primary phone (ST-041) of a hidden branch are read by id and must not stay in the batch.
        await ExecuteAsync("""
            INSERT INTO provider.branch_hours (id, branch_id, schedule_kind, day_of_week, opens_at, closes_at,
              updated_at)
            VALUES (gen_random_uuid(), @hidden::uuid, 'OPENING', 1, '09:00', '21:00', now());
            INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, updated_at)
            VALUES (gen_random_uuid(), @hidden::uuid, '2026-12-14', '2026-12-14', 'CLOSED', now());
            INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at)
            VALUES (@hidden::uuid, 'AVAILABLE', gen_random_uuid(), now(), now() + interval '1 hour');
            INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_primary, is_public, source)
            VALUES (gen_random_uuid(), @hidden::uuid, 'PHONE', '+919800000001', true, true, 'PROVIDER');
            """, new { hidden = HiddenBranch });
        var storefront = Guid.Parse(Storefront);
        var hidden = Guid.Parse(HiddenBranch);
        var day = new DateOnly(2026, 12, 14);
        var christmas = new DateOnly(2026, 12, 25); // the storefront's special day (ProfileSeed)

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var query = new BranchBatchQuery([storefront, hidden], day, christmas, IncludePrimaryPhones: true);
        var batch = await BranchBatch.ReadAsync(connection, null, query, CancellationToken.None);

        Assert.Equal([storefront], batch.Branches.Select(branch => branch.BranchId));
        bool[] RowsHeldFor(Guid id) => [batch.WeeklyHours.Contains(id), batch.SpecialHours.Contains(id),
            batch.LiveStatuses.ContainsKey(id), batch.PrimaryPhones.ContainsKey(id)];
        Assert.Equal([false, false, false, false], RowsHeldFor(hidden));
        Assert.Equal([true, true, true, true], RowsHeldFor(storefront));
    }

    [Fact]
    public async Task A_branch_without_weekly_hours_gets_no_pattern()
    {
        // 01 §4.6: hours not provided are never open now, so the branch fails closed (design §11).
        await ExecuteAsync("DELETE FROM provider.branch_hours WHERE branch_id = @branchId::uuid",
            new { branchId = ServiceAreaOnly });

        await RunAsync(Guid.Empty);

        Assert.Null((await RowsAsync())[Guid.Parse(ServiceAreaOnly)].HoursPatternId);
    }

    [Theory]
    [InlineData("BUSY", 3)]
    [InlineData("AVAILABLE", -1)]
    public async Task Only_a_current_available_live_status_passes_the_live_filter(string status, int expiresInHours)
    {
        // API-20.1: liveStatus=AVAILABLE keeps an AVAILABLE status until it expires (INV-06), never a BUSY one.
        await ExecuteAsync("""
            UPDATE provider.branch_live_status SET status = @status, set_at = @setAt, expires_at = @expiresAt
            WHERE branch_id = @storefront::uuid
            """, new
        {
            status,
            storefront = Storefront,
            setAt = Now.AddHours(-4).UtcDateTime,
            expiresAt = Now.AddHours(expiresInHours).UtcDateTime
        });

        await RunAsync(Guid.Empty);

        Assert.Null((await RowsAsync())[Guid.Parse(Storefront)].LiveAvailableUntil);
    }

    [Fact]
    public async Task A_holiday_within_the_week_is_closed()
    {
        // AC-PROV-05: the storefront closes for Christmas (Friday), which the 8 days from Saturday the 20th reach.
        clock.Advance(TimeSpan.FromDays(6));

        await RunAsync(Guid.Empty);

        Assert.True(await IsOpenAtAsync(Storefront, Now.AddDays(10)));
        Assert.False(await IsOpenAtAsync(Storefront, Now.AddDays(11)));
        Assert.Equal("{[2026-12-25,2026-12-26)}", (await RowsAsync())[Guid.Parse(Storefront)].HoursOverrideDates);
    }

    [Fact]
    public async Task A_full_batch_queues_the_next_which_carries_on_after_it()
    {
        // CS-47: each batch commits on its own and the next starts after the last id it wrote.
        var options = new BranchAvailabilityOptions { BatchSize = 1 };

        await RunAsync(Guid.Empty, options);
        var next = await QueuedAfterIdsAsync();
        await RunAsync(next.Single(), options);

        var first = await FirstPublicBranchIdAsync();
        Assert.Equal(first, next.Single());
        Assert.Equal(2, (await RowsAsync()).Count);
        Assert.Equal(2, (await QueuedAfterIdsAsync()).Count);
    }

    [Fact]
    public async Task The_first_batch_warns_when_rows_run_out_within_two_days()
    {
        // The refresh hasn't run for 6 days: past periods_until a branch reads as closed, so someone must know.
        await WriteRowAsync(Guid.Parse(Storefront), periodsUntil: Now.AddDays(1));

        await RunAsync(Guid.Empty);
        var warnings = logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ToList();
        await RunAsync(Guid.Parse(Storefront));

        Assert.Contains("1 branches' open hours", Assert.Single(warnings).Message, StringComparison.Ordinal);
        Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_placeholder_for_a_new_branch_is_not_warned_about()
    {
        // The indexer's placeholder for a branch the refresh hasn't reached yet (design §12) ends at once, but it was
        // written now: no refresh has been missed.
        await ExecuteAsync("""
            INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, computed_at)
            VALUES (@branchId, '{}', @now, @now - interval '1 millisecond')
            """, new { branchId = Guid.CreateVersion7(), now = Now });

        await RunAsync(Guid.Empty);

        Assert.DoesNotContain(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_second_writer_waits_for_the_first_and_writes_the_later_state()
    {
        // CS-46, CS-48: the first writer holds the row having read AVAILABLE; the live status is then cleared; the
        // second writer, waiting on the row, must read after the lock and write no live status. The row exists
        // already, as on every day after the first: a new row's placeholder insert would make the second writer wait
        // on its own, so only an existing row shows that the FOR UPDATE orders them.
        var writer = Writer();
        var storefront = Guid.Parse(Storefront);
        await WriteRowAsync(storefront);
        await using var firstConnection = await database.DataSource.OpenConnectionAsync();
        await using var first = await firstConnection.BeginTransactionAsync();
        await writer.WriteAsync([storefront], Now, first, CancellationToken.None);

        var second = Task.Run(async () =>
        {
            await using var connection = await database.DataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await writer.WriteAsync([storefront], Now, transaction, CancellationToken.None);
            await transaction.CommitAsync();
        });
        await WaitForALockWaitAsync();
        await ExecuteAsync("DELETE FROM provider.branch_live_status WHERE branch_id = @storefront", new { storefront });
        await first.CommitAsync();
        await second;

        Assert.Null((await RowsAsync())[storefront].LiveAvailableUntil);
    }

    [Fact]
    public async Task A_writer_still_reading_its_source_holds_the_row_until_it_commits()
    {
        // CS-46, CS-48: the window between a writer's lock and its write. Another writer holds the row as the writer's
        // FOR UPDATE leaves it, before it has written anything; the next writer must wait there, not read the source.
        var writer = Writer();
        var storefront = Guid.Parse(Storefront);
        await WriteRowAsync(storefront);
        await using var firstConnection = await database.DataSource.OpenConnectionAsync();
        await using var first = await firstConnection.BeginTransactionAsync();
        await firstConnection.ExecuteAsync(
            "SELECT branch_id FROM search.branch_availability WHERE branch_id = @storefront FOR UPDATE",
            new { storefront }, first);

        var second = Task.Run(async () =>
        {
            await using var connection = await database.DataSource.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await writer.WriteAsync([storefront], Now, transaction, CancellationToken.None);
            await transaction.CommitAsync();
        });
        await WaitForALockWaitAsync();
        await ExecuteAsync("DELETE FROM provider.branch_live_status WHERE branch_id = @storefront", new { storefront });
        await first.CommitAsync();
        await second;

        Assert.Null((await RowsAsync())[storefront].LiveAvailableUntil);
    }

    private BranchAvailabilityWriter Writer(BranchAvailabilityOptions? options = null) =>
        new(new BranchAvailabilityReader(), options ?? new BranchAvailabilityOptions());

    /// <summary>Runs the job the way the job runner does: in one transaction that then commits.</summary>
    private async Task RunAsync(Guid afterId, BranchAvailabilityOptions? options = null)
    {
        options ??= new BranchAvailabilityOptions();
        var job = new BranchAvailabilityRefreshJob(new BranchAvailabilityReader(), Writer(options),
            new JobScheduler(new UuidV7Generator(), clock),
            new BranchAvailabilityDependencies(options, clock, logger.For<BranchAvailabilityRefreshJob>()));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType,
            JsonSerializer.Serialize(new BranchAvailabilityRefreshPayload(afterId), Jobs.PayloadJson), 1, null,
            connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task WaitForALockWaitAsync()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var waiting = await QueryAsync<int>(
                "SELECT count(*)::int FROM pg_stat_activity WHERE wait_event_type = 'Lock'");
            if (waiting.Single() > 0) return;
            await Task.Delay(25);
        }

        throw new TimeoutException("The second writer never waited for the row lock.");
    }

    /// <summary>
    /// A row the refresh wrote <see cref="BranchAvailabilityOptions.PeriodDays"/> before it runs out.
    /// </summary>
    private Task WriteRowAsync(Guid branchId, DateTimeOffset? periodsUntil = null)
    {
        var until = periodsUntil ?? Now.AddDays(5);
        return ExecuteAsync("""
            INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, computed_at)
            VALUES (@branchId, '{}', @until, @computedAt)
            """, new { branchId, until, computedAt = until.AddDays(-new BranchAvailabilityOptions().PeriodDays) });
    }

    private async Task<bool> PatternHoldsAsync(string branchId, DateTimeOffset moment) =>
        (await QueryAsync<bool>("""
            SELECT coalesce(pattern.weekly_open_minutes @> @minute, false)
            FROM search.branch_availability availability
            LEFT JOIN search.hours_patterns pattern ON pattern.id = availability.hours_pattern_id
            WHERE availability.branch_id = @branchId::uuid
            """, new { branchId, minute = IndiaWeek.MinuteOfWeek(moment) })).Single();

    private async Task<bool> IsOpenAtAsync(string branchId, DateTimeOffset moment) =>
        (await QueryAsync<bool>("""
            SELECT open_periods @> @moment FROM search.branch_availability WHERE branch_id = @branchId::uuid
            """, new { branchId, moment })).Single();

    private async Task<Dictionary<Guid, AvailabilityRow>> RowsAsync() =>
        (await QueryAsync<AvailabilityRow>("""
            SELECT branch_id AS branchId, periods_until AS periodsUntil, live_available_until AS liveAvailableUntil,
                   hours_pattern_id AS hoursPatternId, hours_override_dates::text AS hoursOverrideDates
            FROM search.branch_availability
            """)).ToDictionary(row => row.BranchId);

    private async Task<List<Guid>> QueuedAfterIdsAsync() =>
        (await QueryAsync<Guid>("""
            SELECT (payload ->> 'afterId')::uuid FROM platform.jobs WHERE type = @type ORDER BY created_at
            """, new { type = BranchAvailabilityRefreshJob.JobTypeName })).ToList();

    private async Task<Guid> FirstPublicBranchIdAsync() =>
        (await QueryAsync<Guid>("SELECT branch_id FROM provider.v_public_branches ORDER BY branch_id LIMIT 1"))
        .Single();

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<List<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }

    private static TestClock ClockAt(DateTimeOffset moment)
    {
        var testClock = new TestClock();
        testClock.Advance(moment - testClock.UtcNow);
        return testClock;
    }

    private sealed record AvailabilityRow
    {
        public Guid BranchId { get; init; }
        public DateTimeOffset PeriodsUntil { get; init; }
        public DateTimeOffset? LiveAvailableUntil { get; init; }
        public int? HoursPatternId { get; init; }
        public string? HoursOverrideDates { get; init; }
    }
}
