using Dapper;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-083 design §9.2, §9.3 and §9.6: a read beside claims, beside another read, and one that stopped half-way.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StarterListingRaceTests(PostgresFixture database) : StarterListingTestBase(database)
{
    private static readonly TestPlace Bakes = new(1, "Tulsi Vana Bakes");
    private static readonly TestPlace Books = new(2, "Navilu Pustaka", 12.9362) { Kind = "books" };

    [Theory]
    [InlineData("DRAFT")]
    [InlineData("SUBMITTED")]
    public async Task A_listing_with_an_open_claim_is_named_for_staff_and_left(string status)
    {
        await StoreAsync(Bakes, Books);
        var business = await BusinessOfAsync(1);
        await OpenClaimAsync(business, status);

        var output = await StoreAsync(Books);

        Assert.Contains($"For staff, as they are claimed or suspended: {business} (LEFT_THE_MAP)", output);
        Assert.Equal(("Tulsi Vana Bakes", "TAKEN"), (await NameAsync(business), await PlaceAsync(1)));
    }

    [Theory]
    [InlineData("""
        UPDATE provider.businesses SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE',
          suspension_reason = 'FAKE_LISTING' WHERE id = @business
        """)]
    [InlineData("UPDATE provider.branches SET status = 'SUSPENDED' WHERE business_id = @business")]
    public async Task A_suspended_listing_stays_so_when_its_shop_is_drawn_again(string suspend)
    {
        await StoreAsync(Bakes, Books);
        var business = await BusinessOfAsync(1);
        await ExecuteAsync(suspend, new { business });

        var output = await StoreAsync(Bakes with { Id = 9 }, Books);

        Assert.Contains($"For staff, as they are claimed or suspended: {business} (LEFT_THE_MAP)", output);
        Assert.Equal(("TAKEN", "LEFT_OUT|DOUBLE"), (await PlaceAsync(1), await PlaceAsync(9)));
    }

    [Fact]
    public async Task A_listing_whose_claim_was_turned_down_ends_as_any_other()
    {
        await StoreAsync(Bakes, Books);
        var business = await BusinessOfAsync(1);
        await OpenClaimAsync(business, "REJECTED");

        await StoreAsync(Books);

        Assert.Equal((StarterListingWriter.RemovedName, "GONE|LEFT_THE_MAP"),
            (await NameAsync(business), await PlaceAsync(1)));
    }

    [Theory]
    [InlineData("MANAGED")]
    [InlineData("UNMANAGED")] // its owner left again: it was theirs, so it stays what they made it
    public async Task A_claimed_listing_is_never_touched_again(string management)
    {
        await StoreAsync(Bakes, Books);
        var business = await BusinessOfAsync(1);
        await ExecuteAsync("UPDATE provider.businesses SET management_status = @management WHERE id = @business",
            new { management, business });

        var renamed = await StoreAsync(Bakes with { Name = "Tulsi Vana Wines" }, Books);
        var gone = await StoreAsync(Books);

        Assert.All([renamed, gone], output => Assert.Contains("Claimed, not touched: 1.", output));
        Assert.Equal(("Tulsi Vana Bakes", "TAKEN"), (await NameAsync(business), await PlaceAsync(1)));
    }

    [Fact]
    public async Task A_claim_sent_in_while_the_read_runs_keeps_its_listing()
    {
        // The claim's own transaction holds the business: the read planned without it, then waits and looks again.
        await StoreAsync(Bakes, Books);
        var business = await BusinessOfAsync(1);
        var path = MapFile(Books with { Name = "Navilu Books" });
        Task<(int Code, string Output)> reading;
        await using (var claiming = await RowGate.HoldAsync(Database.DataSource,
                         "SELECT pg_advisory_xact_lock(@kind, hashtext(@business::text))",
                         new { kind = ProviderLocks.BusinessClaims, business }))
        {
            await claiming.ExecuteAsync("""
                INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
                VALUES (gen_random_uuid(), @business, gen_random_uuid(), 'CLAIM_EXISTING', 'OWNER', 'SUBMITTED')
                """, new { business });
            reading = RunAsync(["starter-listings", "read", path, "--confirm", HashOf(path)]);
            await RowGate.WaitUntilBlockedAsync(Database.DataSource, 1);
            await claiming.CommitAsync();
        }
        var (code, output) = await reading;

        Assert.True(code == 0, output);
        Assert.Contains("1 left as they were: claimed or suspended meanwhile.", output);
        Assert.Equal(("Tulsi Vana Bakes", "TAKEN"), (await NameAsync(business), await PlaceAsync(1)));
        Assert.Equal("Navilu Books", await NameAsync(await BusinessOfAsync(2))); // the rest of the file went in
    }

    [Fact]
    public async Task Only_one_command_runs_at_a_time_and_it_lets_go_at_its_end()
    {
        var path = MapFile(Bakes);
        string[] confirmed = ["starter-listings", "read", path, "--confirm", HashOf(path)];
        (int Code, string Output) beside;
        await using (var other = await Database.DataSource.OpenConnectionAsync())
        {
            await other.ExecuteAsync("SELECT pg_advisory_lock(@key)", new { key = ProviderLocks.StarterListings });
            beside = await RunAsync(confirmed);
            await other.ExecuteAsync("SELECT pg_advisory_unlock(@key)", new { key = ProviderLocks.StarterListings });
        }

        Assert.Equal((1, "Another starter-listings command is running."), (beside.Code, beside.Output.Trim()));
        Assert.Null(await PlaceAsync(1));
        await StoreAsync(Bakes);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM pg_locks WHERE locktype = 'advisory' AND objid = @key",
            new { key = (long)ProviderLocks.StarterListings }));
    }

    [Fact]
    public async Task A_read_that_was_stopped_goes_on_where_it_was()
    {
        // Two batches; the operator presses Ctrl+C when the second begins.
        var places = Enumerable.Range(1, StarterListingWriter.BatchSize + 10)
            .Select(number => new TestPlace(number, $"Tulsi Vana {number}")).ToArray();
        var path = MapFile(places);
        string[] confirmed = ["starter-listings", "read", path, "--confirm", HashOf(path)];
        using var stop = new CancellationTokenSource();

        var (code, output) = await RunAsync(confirmed, new StoppingIds(stop), ct: stop.Token);

        Assert.Equal(StarterListingCli.CancelledExitCode, code);
        Assert.Contains("Stopped.", output);
        Assert.Equal((StarterListingWriter.BatchSize, 1, 0), await StoredAsync());

        var (again, goesOn) = await RunAsync(confirmed);

        Assert.True(again == 0, goesOn);
        Assert.Contains($"New: 10. Changed: 0. As they were: {StarterListingWriter.BatchSize}.", goesOn);
        Assert.Equal((places.Length, 1, 1), await StoredAsync());
    }

    private Task<string> NameAsync(Guid business) => ScalarAsync<string>(
        "SELECT display_name FROM provider.businesses WHERE id = @business", new { business });

    private async Task<(int Places, int Unfinished, int Finished)> StoredAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, int, int)>("""
            SELECT (SELECT count(*)::int FROM provider.starter_places place
                    JOIN provider.branches branch ON branch.business_id = place.business_id),
                   count(*) FILTER (WHERE finished_at IS NULL)::int, count(finished_at)::int
            FROM provider.starter_reads
            """);
    }

    /// <summary>
    /// Stops the command at the second batch's first id: the read takes one, and each new listing two.
    /// </summary>
    private sealed class StoppingIds(CancellationTokenSource stop) : IIdGenerator
    {
        private int _given;

        public Guid NewId()
        {
            if (++_given == 2 + (2 * StarterListingWriter.BatchSize)) stop.Cancel();
            return Guid.CreateVersion7();
        }
    }
}
