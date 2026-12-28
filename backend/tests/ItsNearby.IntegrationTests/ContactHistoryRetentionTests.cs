using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-065 (05 §4; security review ST-051 S-19): the numbers a shop had before are blanked 90 days after they were
/// replaced; the record of the change stays, as the phone rule counts it (01 §4.5).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ContactHistoryRetentionTests(PostgresFixture database) : OwnerlessBusinessTestBase(database)
{
    private const string OldNumber = "+919876500041";

    [Fact]
    public async Task Numbers_replaced_90_days_ago_go_and_the_record_of_the_change_stays()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var due = await ChangedAsync(shop, 90);
        var recent = await ChangedAsync(shop, 89);
        var before = await RecordOfAsync(due);

        await RunAsync();

        Assert.Empty(await NumbersOfAsync(due));
        Assert.Equal(before, await RecordOfAsync(due));
        Assert.Equal([OldNumber], await NumbersOfAsync(recent));
    }

    [Fact]
    public async Task Numbers_stay_while_staff_have_the_branchs_phone_changes_to_check()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var due = await ChangedAsync(shop, 120);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);

        await RunAsync();
        Assert.Equal([OldNumber], await NumbersOfAsync(due));

        await ExecuteAsync("""
            UPDATE provider.branches SET contact_review_reason = NULL, contact_review_since = NULL WHERE id = @id
            """, shop.BranchId);
        await RunAsync();
        Assert.Empty(await NumbersOfAsync(due));
    }

    [Fact]
    public async Task A_change_another_transaction_holds_waits_for_the_next_run()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var (held, free) = (await ChangedAsync(shop, 100), await ChangedAsync(shop, 100));
        await using (var other = await Database.DataSource.OpenConnectionAsync())
        {
            await using var holding = await other.BeginTransactionAsync();
            await other.ExecuteAsync("SELECT 1 FROM provider.branch_contact_changes WHERE id = @held FOR UPDATE",
                new { held }, holding);

            await RunAsync().WaitAsync(TimeSpan.FromSeconds(20));

            Assert.Equal([OldNumber], await NumbersOfAsync(held));
            Assert.Empty(await NumbersOfAsync(free));
        }

        await RunAsync();
        Assert.Empty(await NumbersOfAsync(held));
    }

    [Theory]
    [InlineData(31, "previous_phones = '{}'", true)]
    [InlineData(29, "previous_phones = '{}'", false)]
    [InlineData(31, "previous_phones = ARRAY['+919876500099']", false)]
    [InlineData(31, "previous_phones = '{}', actor_user_id = NULL", false)]
    public async Task The_database_lets_numbers_go_only_whole_and_only_after_30_days(int daysAgo, string change,
        bool isAllowed)
    {
        // The takeover check looks back 30 days (01 §4.5): no setting may blank a number sooner (migration 0082).
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var changed = await ChangedAsync(shop, daysAgo);

        var refusal = await Record.ExceptionAsync(() => ExecuteAsync(
            $"UPDATE provider.branch_contact_changes SET {change} WHERE id = @id", changed));

        Assert.Equal(isAllowed, refusal is null);
        if (!isAllowed) Assert.Contains("append-only", Assert.IsType<PostgresException>(refusal).MessageText);
    }

    [Fact]
    public void The_worker_runs_it_every_day()
    {
        using var worker = Worker();

        Assert.Contains(worker.GetServices<RecurringJob>(), job => job == ContactHistoryRetentionJob.Schedule);
        Assert.Equal(TimeSpan.FromDays(1), ContactHistoryRetentionJob.Schedule.Interval);
    }

    private static ServiceProvider Worker()
    {
        var services = new ServiceCollection().AddLogging();
        ProviderModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        return services.BuildServiceProvider();
    }

    private async Task RunAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var job = new ContactHistoryRetentionJob(BranchContactOptions.From(new ConfigurationBuilder().Build()));
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    /// <summary>A change of the shop's number so many days ago, and a minute more.</summary>
    private async Task<Guid> ChangedAsync(ReadyBranch shop, int daysAgo)
    {
        var id = Guid.CreateVersion7();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, actor_user_id, occurred_at)
            VALUES (@id, @BranchId, ARRAY[@OldNumber], @UserId, now() - make_interval(days => @daysAgo, mins => 1))
            """, new { id, shop.BranchId, OldNumber, shop.Owner.UserId, daysAgo });
        return id;
    }

    private async Task<string[]> NumbersOfAsync(Guid changeId) => await ScalarAsync<string[]>(
        "SELECT previous_phones FROM provider.branch_contact_changes WHERE id = @id", changeId);

    private async Task<string> RecordOfAsync(Guid changeId) => await ScalarAsync<string>("""
        SELECT (to_jsonb(change) - 'previous_phones')::text
        FROM provider.branch_contact_changes change WHERE id = @id
        """, changeId);
}
