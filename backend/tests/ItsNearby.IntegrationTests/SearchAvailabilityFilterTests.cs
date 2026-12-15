using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040 slice 2: the <c>openNow</c> and <c>liveStatus=AVAILABLE</c> filters of <c>GET /v1/search</c> (01 §3.5,
/// API-20.1), inside the probe and the ranked read, so the radius widens past shut branches and every page sees the
/// same set. Each document carries its branch's weekly pattern, override dates and live expiry (design §11), written
/// here by the real <see cref="BranchAvailabilityWriter"/> from a fixed source; a document whose special hours touch
/// yesterday or today reads its branch's open periods instead. A branch with no pattern is never open (fails closed).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchAvailabilityFilterTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task Open_now_keeps_the_branches_open_at_this_moment()
    {
        // 01 §4.6: open now from the hours; a branch whose hours ended, or with no pattern, is closed.
        var open = OfferAt(1);
        var closed = OfferAt(2);
        var noPattern = OfferAt(3);
        var openBranch = BranchAt(4, "Ceiling fan repairs", Fans);
        await SeedAsync([open, closed, noPattern], [openBranch]);
        await WriteAvailabilityAsync(open.BranchId, OpenNow);
        await WriteAvailabilityAsync(closed.BranchId, (Now.AddDays(-1), Now.AddHours(-1)));
        await WriteAvailabilityAsync(openBranch.BranchId, (Now.AddMinutes(-5), Now.AddMinutes(5)));
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = await SearchAsync(client, Near("ceiling fan"));
        var openNow = await SearchAsync(client, Near("ceiling fan", "&openNow=true"));

        Assert.Equal(4, IdsOf(unfiltered).Count);
        Assert.Equal(new[] { open.Id, openBranch.Id }.Order(), IdsOf(openNow).Order());
    }

    [Fact]
    public async Task Available_now_keeps_the_live_statuses_that_havent_expired()
    {
        // 01 §3.5 "Available now (recently confirmed)", PROV-06.1: an expired AVAILABLE is not current.
        var current = OfferAt(1);
        var expired = OfferAt(2);
        var none = OfferAt(3);
        await SeedAsync([current, expired, none]);
        await WriteAvailabilityAsync(current.BranchId, liveAvailableUntil: Now.AddHours(2));
        await WriteAvailabilityAsync(expired.BranchId, liveAvailableUntil: Now.AddMinutes(-1));
        await WriteAvailabilityAsync(none.BranchId);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&liveStatus=AVAILABLE"));

        Assert.Equal([current.Id], IdsOf(response));
    }

    [Fact]
    public async Task Both_filters_keep_only_branches_that_pass_each()
    {
        var both = OfferAt(1);
        var onlyOpen = OfferAt(2);
        var onlyAvailable = OfferAt(3);
        await SeedAsync([both, onlyOpen, onlyAvailable]);
        await WriteAvailabilityAsync(both.BranchId, OpenNow, Now.AddHours(1));
        await WriteAvailabilityAsync(onlyOpen.BranchId, OpenNow);
        await WriteAvailabilityAsync(onlyAvailable.BranchId, liveAvailableUntil: Now.AddHours(1));
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(),
            Near("ceiling fan", "&openNow=true&liveStatus=AVAILABLE"));

        Assert.Equal([both.Id], IdsOf(response));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task On_a_day_with_special_hours_the_open_periods_decide_not_the_weekly_hours(int specialDayOffset)
    {
        // 01 §4.6: special hours override the weekly ones; open now reads yesterday's hours too (overnight), so special
        // hours yesterday also send the document to its branch's open periods.
        var shutBySpecialHours = OfferAt(1);
        var openBySpecialHours = OfferAt(2);
        await SeedAsync([shutBySpecialHours, openBySpecialHours]);
        var specialDay = IndiaWeek.LocalDate(Now).AddDays(specialDayOffset);
        await WriteAvailabilityAsync(shutBySpecialHours.BranchId, LaterToday, weekly: OpenNow, specialDay: specialDay);
        await WriteAvailabilityAsync(openBySpecialHours.BranchId, OpenNow, weekly: LaterToday, specialDay: specialDay);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&openNow=true"));

        Assert.Equal([openBySpecialHours.Id], IdsOf(response));
    }

    [Fact]
    public async Task The_radius_widens_past_shut_branches_when_only_open_ones_are_asked_for()
    {
        // 01 §3.4 sufficient(results) counts what the filters let through (search-relevance review §9): 3 exact offers
        // within 5 km are enough unfiltered; with open now only the one at 15 km counts, so the ladder reaches 50.
        var shut = new[] { 1.0, 2, 3 }.Select(kilometres => OfferAt(kilometres)).ToList();
        var open = OfferAt(15);
        await SeedAsync([.. shut, open]);
        await WriteAvailabilityAsync(open.BranchId, OpenNow);
        // Shut, not unknown: they have hours that start later, so the hours decide, not a missing pattern.
        foreach (var offer in shut) await WriteAvailabilityAsync(offer.BranchId, LaterToday);
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = await SearchAsync(client, Near("ceiling fan"));
        var openNow = await SearchAsync(client, Near("ceiling fan", "&openNow=true"));

        Assert.Equal(5, unfiltered.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal(50, openNow.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal([open.Id], IdsOf(openNow));
    }

    [Fact]
    public async Task A_query_of_only_a_place_filters_by_open_now_too()
    {
        // The place probe reads documents through its own column list (PlaceSearchSql), which must carry the filter's
        // columns. It runs only when the first ring falls short (LOC-03.1: 3 exact offers are enough): here 5 km holds
        // 1 open offer and 2 shut ones, 20 km the 3 open ones, so open now widens to 20 km where 5 km does without it.
        var whitefield = await WhitefieldCentreAsync();
        var open = new[] { 3.0, 12, 13 }.Select(kilometres => OfferAt(0) with
        {
            PublicPoint = East(kilometres, whitefield)
        }).ToList();
        var shut = new[] { 1.0, 2, 11 }.Select(kilometres => OfferAt(0) with
        {
            PublicPoint = East(kilometres, whitefield)
        }).ToList();
        await SeedAsync([.. open, .. shut]);
        foreach (var offer in open) await WriteAvailabilityAsync(offer.BranchId, OpenNow);
        foreach (var offer in shut) await WriteAvailabilityAsync(offer.BranchId, LaterToday);
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = await SearchAsync(client, Near("whitefield"));
        var openNow = await SearchAsync(client, Near("whitefield", "&openNow=true"));

        Assert.Equal((5, 20), (RadiusOf(unfiltered), RadiusOf(openNow)));
        Assert.Equal(open.Select(offer => offer.Id), IdsOf(openNow));
    }

    [Fact]
    public async Task The_next_page_of_a_filtered_search_continues_the_same_set_when_no_hours_changed_between()
    {
        // 07 SR-5: the filter is part of the cursor's search, so page 2 continues page 1's set. Each page filters at
        // its own request's moment (as inStockOnly does), so a branch that closes between the two pages leaves page
        // 2: the pages agree only while nothing has opened or closed in between (architect review).
        var offers = Enumerable.Range(1, 6).Select(index => OfferAt(index * 0.5)).ToList();
        await SeedAsync(offers);
        foreach (var (offer, index) in offers.Select((offer, index) => (offer, index)))
            await WriteAvailabilityAsync(offer.BranchId, index % 2 == 0 ? OpenNow : LaterToday);
        await using var api = Api();
        var client = api.CreateClient();

        var first = await SearchAsync(client, Near("ceiling fan", "&openNow=true&limit=2"));
        var cursor = Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        var second = await SearchAsync(client, Near("ceiling fan", $"&openNow=true&limit=2&cursor={cursor}"));

        Assert.Equal(offers.Where((_, index) => index % 2 == 0).Select(offer => offer.Id),
            IdsOf(first).Concat(IdsOf(second)));
    }

    [Fact]
    public async Task A_document_the_indexer_adds_takes_its_branchs_values_at_once()
    {
        // Design §11: a new offer of an open branch passes the filters without waiting for the daily refresh.
        var existing = OfferAt(1);
        await SeedAsync([existing]);
        await WriteAvailabilityAsync(existing.BranchId, OpenNow, Now.AddHours(1));
        var added = OfferAt(2) with { Id = Guid.CreateVersion7(), BranchId = existing.BranchId };

        await ReindexOffersAsync([added]);
        await using var api = Api();
        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&openNow=true&liveStatus=AVAILABLE"));

        Assert.Equal(new[] { existing.Id, added.Id }.Order(), IdsOf(response).Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_indexer_waits_for_an_availability_write_under_way_and_copies_what_it_wrote(bool hasRow)
    {
        // CS-46, CS-48 (architect review §12): the writer has written the branch but not committed when the indexer
        // adds an offer of it. Without its lock on the branch's row the indexer would copy the old values (none), and
        // the writer's update, which ran before the offer existed, would never reach it. Without a row (a new branch)
        // the indexer's placeholder insert is what waits.
        var existing = OfferAt(1);
        await SeedAsync([existing]);
        if (!hasRow)
            await ExecuteAsync("DELETE FROM search.branch_availability WHERE branch_id = @branchId",
                new { branchId = existing.BranchId });
        var added = OfferAt(2) with { Id = Guid.CreateVersion7(), BranchId = existing.BranchId };
        await using var writerConnection = await Database.DataSource.OpenConnectionAsync();
        await using var writing = await writerConnection.BeginTransactionAsync();
        await WriterOf(Availability(existing.BranchId, OpenNow)).WriteAsync([existing.BranchId], Now, writing,
            CancellationToken.None);

        var indexing = Task.Run(() => ReindexOffersAsync([added]));
        await WaitForALockWaitAsync();
        await writing.CommitAsync();
        await indexing;
        await using var api = Api();
        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&openNow=true"));

        Assert.Equal(new[] { existing.Id, added.Id }.Order(), IdsOf(response).Order());
    }

    [Fact]
    public async Task An_availability_write_waits_for_an_indexer_under_way_and_reaches_its_new_document()
    {
        // CS-46, CS-48 (design §12), the other order: the indexer has copied the branch's values into a new offer but
        // not committed when the writer changes them. Without the indexer's shared lock on the branch's row the
        // writer's update would not see the uncommitted offer, which would keep the old values.
        var existing = OfferAt(1);
        await SeedAsync([existing]);
        await WriteAvailabilityAsync(existing.BranchId, LaterToday);
        var added = OfferAt(2) with { Id = Guid.CreateVersion7(), BranchId = existing.BranchId };
        await using var indexerConnection = await Database.DataSource.OpenConnectionAsync();
        await using var indexing = await indexerConnection.BeginTransactionAsync();
        await ReindexOffersAsync([added], new IndexingTransaction(indexerConnection, indexing));

        var writing = Task.Run(() => WriteAvailabilityAsync(existing.BranchId, OpenNow));
        await WaitForALockWaitAsync();
        await indexing.CommitAsync();
        await writing;
        await using var api = Api();
        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&openNow=true"));

        Assert.Equal(new[] { existing.Id, added.Id }.Order(), IdsOf(response).Order());
    }

    [Fact]
    public async Task A_branch_no_longer_public_takes_its_documents_out_of_the_filters()
    {
        // The writer deletes the branch's row and clears its documents' copies, so they fail closed.
        var leaving = OfferAt(1);
        await SeedAsync([leaving]);
        await WriteAvailabilityAsync(leaving.BranchId, OpenNow, Now.AddHours(1));

        await WriteAsync(leaving.BranchId, WriterOf());
        var copies = await CopiesOfAsync(leaving.Id);

        Assert.Equal((null, null, null), (copies.HoursPatternId, copies.HoursOverrideDates, copies.LiveAvailableUntil));
    }

    [Fact]
    public async Task When_the_refresh_stops_a_branch_past_its_window_reads_as_closed()
    {
        // Architect review of ST-040 (MAJOR): its weekly hours still say open, but the refresh stopped, so the
        // special hours after its window are unknown: it fails closed. A branch still inside its window is unaffected.
        var stale = OfferAt(1);
        var fresh = OfferAt(2);
        await SeedAsync([stale, fresh]);
        await WriteAvailabilityAsync(stale.BranchId, OpenNow);
        await WriteAvailabilityAsync(fresh.BranchId, OpenNow);
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE search.branch_availability
                SET open_periods = tstzmultirange(tstzrange(@now - interval '9 days', @now - interval '1 hour')),
                    periods_until = @now - interval '1 hour', computed_at = @now - interval '9 days'
                WHERE branch_id = @branchId
                """, new { now = Now, branchId = stale.BranchId });
        await using var api = Api();

        var openNow = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&openNow=true"));
        await WriteAvailabilityAsync(stale.BranchId, OpenNow); // the refresh runs again
        var refreshed = await SearchAsync(api.CreateClient(), Near("ceiling fan", "&openNow=true"));

        Assert.Equal([fresh.Id], IdsOf(openNow));
        Assert.Equal(new[] { stale.Id, fresh.Id }.Order(), IdsOf(refreshed).Order());
    }

    [Fact]
    public async Task A_refresh_that_changes_nothing_rewrites_no_document()
    {
        // Design §11: the daily refresh writes a document only when its branch's values changed, so the busy table
        // isn't rewritten every day.
        var offer = OfferAt(1);
        await SeedAsync([offer]);
        await WriteAvailabilityAsync(offer.BranchId, OpenNow, Now.AddHours(1));
        var before = await CopiesOfAsync(offer.Id);

        await WriteAvailabilityAsync(offer.BranchId, OpenNow, Now.AddHours(1));
        var after = await CopiesOfAsync(offer.Id);

        Assert.NotNull(after.HoursPatternId);
        Assert.Equal(before.RowVersion, after.RowVersion);
    }

    private static int RadiusOf(System.Text.Json.JsonElement response) =>
        response.GetProperty("location").GetProperty("radiusKm").GetInt32();

    /// <summary>Hours that hold the request's moment.</summary>
    private static (DateTimeOffset Start, DateTimeOffset End) OpenNow => (Now.AddHours(-1), Now.AddHours(1));

    /// <summary>Hours that open after the request's moment: a shut branch with hours.</summary>
    private static (DateTimeOffset Start, DateTimeOffset End) LaterToday => (Now.AddHours(2), Now.AddHours(3));

    /// <summary>
    /// Writes a branch's availability as the refresh job does: open periods <paramref name="period"/>, weekly hours
    /// covering <paramref name="weekly"/> (by default the same span, every week), special hours on
    /// <paramref name="specialDay"/>, and a live-status expiry.
    /// </summary>
    private Task WriteAvailabilityAsync(Guid branchId, (DateTimeOffset Start, DateTimeOffset End)? period = null,
        DateTimeOffset? liveAvailableUntil = null, (DateTimeOffset Start, DateTimeOffset End)? weekly = null,
        DateOnly? specialDay = null) =>
        WriteAsync(branchId,
            WriterOf(Availability(branchId, period, liveAvailableUntil, weekly ?? period, specialDay)));

    private async Task WriteAsync(Guid branchId, BranchAvailabilityWriter writer)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await writer.WriteAsync([branchId], Now, transaction, CancellationToken.None);
        await transaction.CommitAsync();
    }

    private static BranchAvailability Availability(Guid branchId, (DateTimeOffset Start, DateTimeOffset End)? period,
        DateTimeOffset? liveAvailableUntil = null, (DateTimeOffset Start, DateTimeOffset End)? weekly = null,
        DateOnly? specialDay = null) =>
        new(branchId,
            period is { } open ? [new TimeRange(open.Start, open.End)] : [],
            (weekly ?? period) is { } hours ? WeekMinutesOf(hours.Start, hours.End) : null,
            specialDay is { } day ? [new DateSpan(day, day)] : [],
            liveAvailableUntil);

    /// <summary>
    /// The minutes of the week from <paramref name="start"/> to <paramref name="end"/>, split at Monday.
    /// </summary>
    private static List<WeekMinutes> WeekMinutesOf(DateTimeOffset start, DateTimeOffset end)
    {
        var first = IndiaWeek.MinuteOfWeek(start);
        var last = first + (int)Math.Ceiling((end - start).TotalMinutes);
        return last <= IndiaWeek.MinutesPerWeek
            ? [new WeekMinutes(first, last)]
            : [new WeekMinutes(first, IndiaWeek.MinutesPerWeek), new WeekMinutes(0, last - IndiaWeek.MinutesPerWeek)];
    }

    private static BranchAvailabilityWriter WriterOf(params BranchAvailability[] publicBranches) =>
        new(new FixedAvailabilitySource(publicBranches), new BranchAvailabilityOptions());

    private async Task WaitForALockWaitAsync()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var connection = await Database.DataSource.OpenConnectionAsync();
            if (await connection.ExecuteScalarAsync<int>(
                    "SELECT count(*)::int FROM pg_stat_activity WHERE wait_event_type = 'Lock'") > 0)
                return;
            await Task.Delay(25);
        }

        throw new TimeoutException("The indexer never waited for the branch's availability row.");
    }

    private async Task<DocumentCopies> CopiesOfAsync(Guid documentId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<DocumentCopies>("""
            SELECT hours_pattern_id AS hoursPatternId, hours_override_dates::text AS hoursOverrideDates,
                   live_available_until AS liveAvailableUntil, xmin::text AS rowVersion
            FROM search.search_documents WHERE id = @documentId
            """, new { documentId });
    }

    private sealed record DocumentCopies
    {
        public int? HoursPatternId { get; init; }
        public string? HoursOverrideDates { get; init; }
        public DateTimeOffset? LiveAvailableUntil { get; init; }
        public required string RowVersion { get; init; }
    }

    /// <summary>The Provider module's answer for these public branches; any other branch isn't public.</summary>
    private sealed class FixedAvailabilitySource(IReadOnlyList<BranchAvailability> publicBranches)
        : IBranchAvailabilitySource
    {
        public Task<IReadOnlyList<BranchAvailability>> ReadAsync(IReadOnlyCollection<Guid> branchIds,
            DateTimeOffset from, DateTimeOffset until, System.Data.Common.DbTransaction transaction,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<BranchAvailability>>(
                publicBranches.Where(branch => branchIds.Contains(branch.BranchId)).ToList());

        public Task<IReadOnlyList<Guid>> ListPublicBranchIdsAsync(Guid afterId, int limit,
            System.Data.Common.DbTransaction transaction, CancellationToken ct) =>
            throw new NotSupportedException("The filter tests write chosen branches only.");
    }
}
