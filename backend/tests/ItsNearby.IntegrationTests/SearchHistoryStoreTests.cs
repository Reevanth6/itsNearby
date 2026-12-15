using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// 03 §3.7 <c>engagement.search_history</c> (ENG-02, API-30.7, DEC-020; ST-033): one entry per query, newest first,
/// at most 50, none older than 90 days, the recording setting, and a user reaching only their own entries.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchHistoryStoreTests(PostgresFixture database)
{
    private static readonly IReadOnlyDictionary<string, string> NoFilters = new Dictionary<string, string>();

    private readonly TestClock clock = new();
    private readonly Guid user = Guid.CreateVersion7();

    [Fact]
    public async Task A_repeated_query_moves_to_the_top_once_whatever_its_case_and_keeps_its_id()
    {
        var store = Store();
        await RememberAsync(store, "Fan");
        await RememberAsync(store, "plumber");
        var first = (await store.RecentAsync(user, CancellationToken.None))[1];

        await RememberAsync(store, "fan");

        var recent = await store.RecentAsync(user, CancellationToken.None);
        Assert.Equal(["fan", "plumber"], recent.Select(entry => entry.QueryText));
        Assert.Equal(first.Id, recent[0].Id);
        Assert.Equal(clock.UtcNow, recent[0].SearchedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Only_the_newest_entries_are_kept()
    {
        // ENG-02: 50 recent searches, first in first out (3 here).
        var store = Store(maxEntries: 3);
        foreach (var query in new[] { "one", "two", "three", "four", "five" }) await RememberAsync(store, query);

        Assert.Equal(["five", "four", "three"],
            (await store.RecentAsync(user, CancellationToken.None)).Select(entry => entry.QueryText));
        Assert.Equal(3, await CountAsync(user));
    }

    [Fact]
    public async Task Entries_older_than_90_days_are_hidden_and_the_worker_deletes_them()
    {
        // 03 §3.7 retention (OD-11); hidden as soon as they are due, deleted by the hourly job.
        var store = Store();
        await RememberAsync(store, "old");
        clock.Advance(TimeSpan.FromDays(90) + TimeSpan.FromMinutes(1));
        await RememberAsync(store, "new");

        Assert.Equal(["new"], (await store.RecentAsync(user, CancellationToken.None)).Select(entry => entry.QueryText));
        await RunCleanupAsync();
        Assert.Equal(1, await CountAsync(user));
    }

    [Fact]
    public async Task The_hourly_purge_skips_rows_another_transaction_holds_instead_of_waiting_for_them()
    {
        // CS-45: a clear or the account-deletion purge holding a user's rows never waits on, or deadlocks with, the
        // hourly purge; the rows it skipped go with that delete, or with the next hour's purge.
        var store = Store();
        var otherUser = Guid.CreateVersion7();
        await RememberAsync(store, "old");
        await RememberAsync(store, new SearchToRemember(otherUser, "old", "en", null, NoFilters));
        clock.Advance(TimeSpan.FromDays(90) + TimeSpan.FromMinutes(1));
        await using var clearing = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await clearing.BeginTransactionAsync();
        await clearing.ExecuteAsync("SELECT id FROM engagement.search_history WHERE user_id = @user FOR UPDATE",
            new { user }, transaction);

        await RunCleanupAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var whileHeld = (await CountAsync(user), await CountAsync(otherUser));
        await transaction.RollbackAsync();
        await RunCleanupAsync();

        Assert.Equal((1, 0), whileHeld);
        Assert.Equal(0, await CountAsync(user));
    }

    [Fact]
    public async Task Turning_recording_off_keeps_what_is_there_and_nothing_new()
    {
        // ENG-02: the user can disable history recording; clearing is separate.
        var store = Store();
        await RememberAsync(store, "fan");
        Assert.True((await store.GetSettingsAsync(user, CancellationToken.None)).IsRecordingEnabled);

        await store.SaveSettingsAsync(user, new SearchHistorySettings(false), CancellationToken.None);
        await RememberAsync(store, "plumber");
        var whileOff = await store.RecentAsync(user, CancellationToken.None);
        await store.SaveSettingsAsync(user, new SearchHistorySettings(true), CancellationToken.None);
        await RememberAsync(store, "tap");

        Assert.Equal(["fan"], whileOff.Select(entry => entry.QueryText));
        Assert.Equal(["tap", "fan"],
            (await store.RecentAsync(user, CancellationToken.None)).Select(entry => entry.QueryText));
        Assert.True((await store.GetSettingsAsync(user, CancellationToken.None)).IsRecordingEnabled);
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT version FROM engagement.search_history_settings WHERE user_id = @user", new { user }));
    }

    [Fact]
    public async Task A_user_reaches_only_their_own_entries()
    {
        // API-30.7 DELETE /{id}: another user's id is as unknown as a made-up one (03 §4.1).
        var store = Store();
        var someoneElse = Guid.CreateVersion7();
        await RememberAsync(store, "fan");
        await RememberAsync(store, new SearchToRemember(someoneElse, "fan", "en", null, NoFilters));
        var entry = Assert.Single(await store.RecentAsync(user, CancellationToken.None));

        Assert.False(await store.RemoveAsync(someoneElse, entry.Id, CancellationToken.None));
        Assert.True(await store.RemoveAsync(user, entry.Id, CancellationToken.None));
        Assert.False(await store.RemoveAsync(user, entry.Id, CancellationToken.None));
        await store.ClearAsync(user, CancellationToken.None);
        Assert.Equal(1, await CountAsync(someoneElse));
    }

    [Fact]
    public async Task Locale_locality_and_filters_are_kept_and_never_coordinates()
    {
        var store = Store();
        var locality = Guid.CreateVersion7();
        var filters = new Dictionary<string, string> { ["radiusKm"] = "10", ["verifiedOnly"] = "true" };

        await RememberAsync(store, new SearchToRemember(user, "ಫ್ಯಾನ್", "kn", locality, filters));
        await RememberAsync(store, "no filters");

        var recent = await store.RecentAsync(user, CancellationToken.None);
        Assert.Empty(recent[0].Filters);
        Assert.Equal(("ಫ್ಯಾನ್", "kn", (Guid?)locality), (recent[1].QueryText, recent[1].Locale,
            recent[1].LocalityId));
        Assert.Equal(filters, recent[1].Filters);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var columns = await connection.QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'engagement' AND table_name = 'search_history'
            """);
        Assert.DoesNotContain(columns, column => column.Contains("lat") || column.Contains("lon")
            || column.Contains("point"));
    }

    [Fact]
    public async Task Two_replicas_recording_the_same_query_at_once_keep_it_once()
    {
        // CS-46, CS-48: the other replica's uncommitted entry holds this one at the unique index; when it commits,
        // this one updates it instead of adding a second.
        var store = Store();
        await using var otherReplica = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await otherReplica.BeginTransactionAsync();
        await otherReplica.ExecuteAsync("""
            INSERT INTO engagement.search_history (id, user_id, query_text, searched_at)
            VALUES (@id, @user, 'FAN', @searchedAt)
            """, new { id = Guid.CreateVersion7(), user, searchedAt = clock.UtcNow.AddMinutes(-1) }, transaction);

        var remembering = RememberAsync(store, "fan");
        var wasHeld = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, otherReplica.ProcessID);
        await transaction.CommitAsync();
        await remembering;

        Assert.True(wasHeld);
        var entry = Assert.Single(await store.RecentAsync(user, CancellationToken.None));
        Assert.Equal("fan", entry.QueryText);
        Assert.Equal(1, await CountAsync(user));
    }

    [Fact]
    public async Task A_recording_waits_for_another_of_the_same_user_so_its_trim_keeps_an_entry_just_searched_again()
    {
        // CS-45..48: the other replica has re-searched the oldest entry and not committed yet. Without the user's
        // lock this recording's trim would still see that entry as the oldest and delete it once the other commits.
        var store = Store(maxEntries: 3);
        foreach (var query in new[] { "oldest", "two", "three" }) await RememberAsync(store, query);
        clock.Advance(TimeSpan.FromSeconds(1));
        await using var otherReplica = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await otherReplica.BeginTransactionAsync();
        await otherReplica.ExecuteAsync(SearchHistoryStore.LockUserHistory, new { userId = user }, transaction);
        await otherReplica.ExecuteAsync("""
            UPDATE engagement.search_history SET searched_at = @searchedAt
            WHERE user_id = @user AND query_text = 'oldest'
            """, new { searchedAt = clock.UtcNow, user }, transaction);

        var remembering = RememberAsync(store, "four");
        var wasHeld = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, otherReplica.ProcessID);
        await transaction.CommitAsync();
        await remembering;

        Assert.True(wasHeld);
        Assert.Equal(["four", "oldest", "three"],
            (await store.RecentAsync(user, CancellationToken.None)).Select(entry => entry.QueryText));
        Assert.Equal(3, await CountAsync(user));
    }

    [Fact]
    public async Task Clearing_waits_for_a_recording_in_flight_and_deletes_its_entry_too()
    {
        // CS-45..48: without the user's lock the clear and a recording's trim could lock the same rows in opposite
        // orders and deadlock; with it they take turns and the clear sees the recording's entry.
        var store = Store(maxEntries: 3);
        foreach (var query in new[] { "one", "two", "three" }) await RememberAsync(store, query);
        await using var recording = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await recording.BeginTransactionAsync();
        await recording.ExecuteAsync(SearchHistoryStore.LockUserHistory, new { userId = user }, transaction);
        await recording.ExecuteAsync("""
            INSERT INTO engagement.search_history (id, user_id, query_text, searched_at)
            VALUES (@id, @user, 'four', @searchedAt)
            """, new { id = Guid.CreateVersion7(), user, searchedAt = clock.UtcNow }, transaction);

        var clearing = store.ClearAsync(user, CancellationToken.None);
        var wasHeld = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, recording.ProcessID);
        await transaction.CommitAsync();
        await clearing;

        Assert.True(wasHeld);
        Assert.Equal(0, await CountAsync(user));
    }

    [Fact]
    public async Task A_recording_cancelled_while_waiting_for_the_users_lock_leaves_it_free()
    {
        // CS-44, CS-48: a cancelled wait ends its transaction, so the next recording isn't held by it.
        var store = Store();
        await using var otherReplica = await database.DataSource.OpenConnectionAsync();
        var transaction = await otherReplica.BeginTransactionAsync();
        await otherReplica.ExecuteAsync(SearchHistoryStore.LockUserHistory, new { userId = user }, transaction);
        using var cancellation = new CancellationTokenSource();

        var remembering = RememberAsync(store, new SearchToRemember(user, "fan", "en", null, NoFilters),
            cancellation.Token);
        var wasHeld = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, otherReplica.ProcessID);
        await cancellation.CancelAsync();
        var cancelled = await Record.ExceptionAsync(() => remembering);
        await transaction.RollbackAsync();
        await transaction.DisposeAsync();
        await RememberAsync(store, "plumber").WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(wasHeld);
        Assert.IsAssignableFrom<OperationCanceledException>(cancelled);
        Assert.Equal(["plumber"],
            (await store.RecentAsync(user, CancellationToken.None)).Select(entry => entry.QueryText));
    }

    private SearchHistoryStore Store(int maxEntries = 50) =>
        new(new NpgsqlConnectionFactory(database.DataSource), new UuidV7Generator(), clock,
            new SearchHistoryOptions { MaxEntries = maxEntries });

    private Task RememberAsync(SearchHistoryStore store, string query)
    {
        clock.Advance(TimeSpan.FromSeconds(1));
        return RememberAsync(store, new SearchToRemember(user, query, "en", null, NoFilters));
    }

    private async Task RememberAsync(SearchHistoryStore store, SearchToRemember search, CancellationToken ct = default)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync(CancellationToken.None);
        await store.RememberAsync(search, connection, ct);
    }

    private Task<int> CountAsync(Guid userId) =>
        ScalarAsync<int>("SELECT count(*) FROM engagement.search_history WHERE user_id = @userId", new { userId });

    private async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }

    /// <summary>Runs the purge the way the job runner does: in one transaction that then commits.</summary>
    private async Task RunCleanupAsync()
    {
        var handler = new SearchHistoryCleanup(clock, new SearchHistoryOptions());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await handler.HandleAsync(new JobExecution(Guid.CreateVersion7(), handler.JobType,
            JsonSerializer.Serialize(new { windowStart = clock.UtcNow }), 1, null, connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }
}
