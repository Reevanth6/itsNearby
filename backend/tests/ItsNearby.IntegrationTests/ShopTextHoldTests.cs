using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-100 slice 1 (design §2, §5, §6): a shop's description, each branch's name and address, and the labels of its
/// special hours are read for barred words as they are saved, each held on its own (DEC-132 item 2).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ShopTextHoldTests(PostgresFixture database) : BusinessProfileTestBase(database)
{
    private static readonly UuidV7Generator Ids = new();

    [Fact]
    public async Task A_word_in_the_description_holds_the_description()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);

        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { description = "Snacks and cold beer" });

        Assert.Equal((ScreenedText.Version, "DESCRIPTION"), await CheckOfAsync("businesses", ready.BusinessId));
        Assert.Equal(["DESCRIPTION WAITING beer"], await HoldsAsync(ready.BusinessId));
    }

    [Theory]
    [InlineData("name", "Meera Wines", "NAME", "NAME WAITING wines")]
    [InlineData("nameKn", "ಮೀರಾ ಬಾರ್", "NAME", "NAME WAITING ಬಾರ್")]
    [InlineData("name", "Meera Barbers", "", null)]
    public async Task A_word_in_a_branchs_name_holds_the_name_and_not_its_address(string field, string name,
        string hidden, string? hold)
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);

        await PatchedAsync(host, ready.Owner.Token, ready.Branch, new Dictionary<string, object> { [field] = name });

        Assert.Equal((ScreenedText.Version, hidden), await CheckOfAsync("branches", ready.BranchId));
        Assert.Equal(hold is null ? [] : [hold], await HoldsAsync(ready.BranchId));
    }

    [Fact]
    public async Task A_new_branch_and_a_new_business_are_checked_from_the_start()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);

        Assert.Equal(ScreenedText.Version, (await CheckOfAsync("branches", ready.BranchId)).ListVersion);
        Assert.Equal(ScreenedText.Version, (await CheckOfAsync("businesses", ready.BusinessId)).ListVersion);
    }

    [Fact]
    public async Task A_word_in_a_holiday_label_holds_that_label_alone()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var date = $"{TodayOf(host).AddDays(3):yyyy-MM-dd}";

        var added = await CreatedAsync(await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId,
            new { dateFrom = date, dateTo = date, kind = "CLOSED", note = "Closed, buy whisky next door" }));

        var hours = added.GetProperty("id").GetGuid();
        Assert.Equal((ScreenedText.Version, "LABEL"), await CheckOfAsync("branch_special_hours", hours));
        Assert.Equal(["LABEL WAITING whisky"], await HoldsAsync(hours));
        Assert.Equal((ScreenedText.Version, ""), await CheckOfAsync("branches", ready.BranchId));
    }

    [Fact]
    public async Task Once_the_days_are_over_their_label_no_longer_waits()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var date = $"{TodayOf(host).AddDays(3):yyyy-MM-dd}";
        var hours = (await CreatedAsync(await AddSpecialAsync(host, ready.Owner.Token, ready.BranchId,
            new { dateFrom = date, dateTo = date, kind = "CLOSED", note = "Whisky day" }))).GetProperty("id").GetGuid();
        await RunJobAsync();
        Assert.Equal(["LABEL WAITING whisky"], await HoldsAsync(hours));

        // Only time passes: nothing marks the row as unchecked.
        await ExecuteSqlAsync("""
            UPDATE provider.branch_special_hours SET date_from = date_from - 30, date_to = date_to - 30 WHERE id = @hours
            """, new { hours });
        await RunJobAsync();

        Assert.Equal((ScreenedText.Version, ""), await CheckOfAsync("branch_special_hours", hours));
        Assert.Equal(["LABEL ENDED "], await HoldsAsync(hours));
        var checkedAt = await CheckedAtAsync(hours);
        await RunJobAsync();
        Assert.Equal(checkedAt, await CheckedAtAsync(hours)); // not taken again
    }

    [Theory]
    [InlineData("businesses", "description = 'Cold beer'", "DESCRIPTION")]
    [InlineData("branches", "location_type = 'STOREFRONT', location_source = 'OWNER_GPS', public_address_text = "
        + "'Buy gutkha here', public_point = ST_SetSRID(ST_MakePoint(77.6248, 12.9355), 4326)::geography", "ADDRESS")]
    public async Task A_text_written_past_the_check_is_read_by_the_job(string table, string change, string hidden)
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var id = table == "businesses" ? ready.BusinessId : ready.BranchId;

        await ExecuteSqlAsync($"UPDATE provider.{table} SET {change} WHERE id = @id", new { id });
        Assert.Equal(0, (await CheckOfAsync(table, id)).ListVersion);
        await RunJobAsync();

        Assert.Equal((ScreenedText.Version, hidden), await CheckOfAsync(table, id));
    }

    [Fact]
    public async Task The_check_moves_no_version()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await ExecuteSqlAsync("UPDATE provider.branches SET words_list_version = 0 WHERE id = @id",
            new { id = ready.BranchId });
        var before = (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("version").GetInt32();

        await RunJobAsync();

        var after = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        Assert.Equal(before, after.GetProperty("version").GetInt32());
        Assert.Equal(ScreenedText.Version, (await CheckOfAsync("branches", ready.BranchId)).ListVersion);
    }

    private async Task RunJobAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new WordCheckJob(ProviderTexts.JobType, ProviderTexts.All, new JobScheduler(Ids, new SystemClock()),
            batchSize: 100_000).HandleAsync(new JobExecution(Ids.NewId(), ProviderTexts.JobType, "{}", 1, null,
            connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<DateTime> CheckedAtAsync(Guid hours)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<DateTime>(
            "SELECT words_checked_at FROM provider.branch_special_hours WHERE id = @hours", new { hours });
    }

    private async Task ExecuteSqlAsync(string sql, object parameters)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<(int ListVersion, string Hidden)> CheckOfAsync(string table, Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, string)>(
            $"SELECT words_list_version, array_to_string(words_hidden, ',') FROM provider.{table} WHERE id = @id",
            new { id });
    }

    /// <summary>The holds of a business, a branch or special hours, oldest first: field, state, words.</summary>
    private async Task<List<string>> HoldsAsync(Guid subjectId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>("""
            SELECT field || ' ' || state || ' ' || array_to_string(words_found, ',')
            FROM provider.text_holds WHERE subject_id = @subjectId ORDER BY created_at, id
            """, new { subjectId })).ToList();
    }
}
