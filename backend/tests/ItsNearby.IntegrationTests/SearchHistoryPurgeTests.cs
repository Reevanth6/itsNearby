using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-033 in the worker: a user's search history goes when they ask for their account to be deleted (EVT-04,
/// ID-05.1, DB-01.4) and recording stays off for them, and the history's jobs and settings.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchHistoryPurgeTests(PostgresFixture database)
{
    private static readonly JsonSerializerOptions OutboxJson = new(JsonSerializerDefaults.Web);
    private static readonly IReadOnlyDictionary<string, string> NoFilters = new Dictionary<string, string>();

    [Fact]
    public async Task Asking_for_account_deletion_deletes_the_users_history_and_turns_recording_off_for_no_one_else()
    {
        var leaving = Guid.CreateVersion7();
        var staying = Guid.CreateVersion7();
        foreach (var user in new[] { leaving, staying }) await SeedHistoryAsync(user);
        var deletionRequested = DeletionRequested(leaving);

        await DeliverAsync(deletionRequested);
        await DeliverAsync(deletionRequested); // a redelivery is harmless

        Assert.Equal((0, false), await StateOfAsync(leaving));
        Assert.Equal((1, true), await StateOfAsync(staying));
    }

    [Fact]
    public async Task A_search_finishing_after_the_purge_is_not_kept()
    {
        // ID-05.1: the access token outlives the request by up to 15 minutes, and a search answered just before the
        // gate saw the deletion can still be recording; the setting the purge leaves off keeps nothing new.
        var leaving = Guid.CreateVersion7();

        await DeliverAsync(DeletionRequested(leaving));
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            await Store().RememberAsync(new SearchToRemember(leaving, "fan", "en", null, NoFilters), connection,
                CancellationToken.None);
        }

        Assert.Equal((0, false), await StateOfAsync(leaving));
    }

    [Fact]
    public async Task A_search_being_kept_when_the_purge_arrives_is_deleted_with_the_rest()
    {
        // CS-46..48: the purge waits for the user's lock, so a recording in flight commits first and is then purged.
        var leaving = Guid.CreateVersion7();
        await SeedHistoryAsync(leaving);
        await using var recording = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await recording.BeginTransactionAsync();
        await recording.ExecuteAsync(SearchHistoryStore.LockUserHistory, new { userId = leaving }, transaction);
        await recording.ExecuteAsync("""
            INSERT INTO engagement.search_history (id, user_id, query_text) VALUES (@id, @leaving, 'plumber')
            """, new { id = Guid.CreateVersion7(), leaving }, transaction);

        var purging = DeliverAsync(DeletionRequested(leaving));
        var wasHeld = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, recording.ProcessID);
        await transaction.CommitAsync();
        await purging;

        Assert.True(wasHeld);
        Assert.Equal((0, false), await StateOfAsync(leaving));
    }

    [Fact]
    public async Task An_event_without_a_user_is_refused_so_it_is_retried_and_then_dead_lettered()
    {
        var malformed = DeletionRequested(Guid.CreateVersion7()) with { PayloadJson = "null" };

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => DeliverAsync(malformed));

        Assert.Equal($"Event {malformed.Id} names no userId.", refusal.Message);
    }

    [Fact]
    public void The_worker_gets_the_purge_on_deletion_and_the_hourly_retention_purge()
    {
        var services = WorkerServices();

        EngagementModule.RegisterJobs(services, Settings(("Engagement:SearchHistory:RetentionDays", "30")));
        using var provider = services.BuildServiceProvider();

        var consumer = Assert.IsType<SearchHistoryPurge>(Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal([IdentityEvents.AccountDeletionRequested], consumer.EventTypes);
        Assert.Equal(["engagement.search-history-cleanup", "event.engagement.search-history-purge"],
            provider.GetServices<IJobHandler>().Select(handler => handler.JobType).Order(StringComparer.Ordinal));
        Assert.Equal(TimeSpan.FromHours(1), Assert.Single(provider.GetServices<RecurringJob>()).Interval);
        Assert.Equal(30, provider.GetRequiredService<SearchHistoryOptions>().RetentionDays);
    }

    [Theory]
    [InlineData("MaxEntries")]
    [InlineData("RetentionDays")]
    public void A_size_or_retention_under_one_is_refused_at_start(string setting)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => EngagementModule.RegisterJobs(
            new ServiceCollection(), Settings(($"Engagement:SearchHistory:{setting}", "0"))));

        Assert.Equal($"Engagement:SearchHistory:{setting} must be greater than 0.", refusal.Message);
    }

    [Fact]
    public void The_shipped_worker_settings_keep_50_searches_for_90_days_and_run_the_purge_queue()
    {
        // 03 §3.7, ENG-02 (OD-11 provisional); the dispatcher refuses to start if a consumer's queue isn't run.
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "worker-appsettings.json"), optional: false)
            .Build();
        var services = WorkerServices();
        EngagementModule.RegisterJobs(services, settings);
        using var provider = services.BuildServiceProvider();

        JobQueues.Read(settings).EnsureRunsQueuesOf(provider.GetServices<IEventConsumer>());

        var options = provider.GetRequiredService<SearchHistoryOptions>();
        Assert.Equal((50, 90), (options.MaxEntries, options.RetentionDays));
    }

    private static IntegrationEvent DeletionRequested(Guid userId) => new(Guid.CreateVersion7(),
        IdentityEvents.AccountDeletionRequested, 1, "User", userId, DateTimeOffset.UtcNow, Guid.CreateVersion7(),
        null, userId, JsonSerializer.Serialize(new AccountDeletionRequestedPayload(userId, Guid.CreateVersion7()),
            OutboxJson));

    /// <summary>Delivers the event as the delivery job does: in a transaction that then commits.</summary>
    private async Task DeliverAsync(IntegrationEvent deletionEvent)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new SearchHistoryPurge().HandleAsync(new EventDelivery(deletionEvent, connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task SeedHistoryAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO engagement.search_history (id, user_id, query_text) VALUES (@id, @userId, 'fan');
            INSERT INTO engagement.search_history_settings (user_id, is_recording_enabled) VALUES (@userId, true);
            """, new { id = Guid.CreateVersion7(), userId });
    }

    /// <summary>The user's entries and their recording setting (null: never set, so on).</summary>
    private async Task<(int History, bool? IsRecordingEnabled)> StateOfAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, bool?)>("""
            SELECT (SELECT count(*)::int FROM engagement.search_history WHERE user_id = @userId),
                   (SELECT is_recording_enabled FROM engagement.search_history_settings WHERE user_id = @userId)
            """, new { userId });
    }

    private SearchHistoryStore Store() => new(new NpgsqlConnectionFactory(database.DataSource),
        new UuidV7Generator(), new TestClock(), new SearchHistoryOptions());

    private static IServiceCollection WorkerServices() => new ServiceCollection()
        .AddLogging()
        .AddSingleton<IIdGenerator, UuidV7Generator>()
        .AddSingleton<IClock, SystemClock>()
        .AddSingleton<JobScheduler>();

    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
            .Build();
}
