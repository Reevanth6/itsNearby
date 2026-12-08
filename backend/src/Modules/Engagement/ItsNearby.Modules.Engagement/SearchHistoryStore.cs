using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Engagement;

/// <summary>
/// The search history's size and retention ("Engagement:SearchHistory"; 03 §3.7, ENG-02): the newest
/// <see cref="MaxEntries"/> searches a user, none older than <see cref="RetentionDays"/> days. Build defaults
/// (provisional, OD-11).
/// </summary>
public sealed class SearchHistoryOptions
{
    public const string Section = "Engagement:SearchHistory";

    public int MaxEntries { get; set; } = 50;

    public int RetentionDays { get; set; } = 90;

    public void EnsureValid()
    {
        if (MaxEntries <= 0) throw new InvalidOperationException($"{Section}:MaxEntries must be greater than 0.");
        if (RetentionDays <= 0) throw new InvalidOperationException($"{Section}:RetentionDays must be greater than 0.");
    }
}

/// <summary>Whether new searches are kept (ENG-02: a user can turn recording off).</summary>
public sealed record SearchHistorySettings(bool IsRecordingEnabled);

/// <summary>
/// 03 §3.7 <c>engagement.search_history</c> (ENG-02, API-30.7, DEC-020): a signed-in user's searches, newest first,
/// one entry per query (case ignored), at most <see cref="SearchHistoryOptions.MaxEntries"/>, none older than
/// <see cref="SearchHistoryOptions.RetentionDays"/> days (the worker deletes them, <see cref="SearchHistoryCleanup"/>).
/// No coordinates are kept (03 §3.7).
/// </summary>
/// <remarks>
/// Concurrency (CS-45, CS-46): a recording's transaction first takes the user's advisory lock
/// (<see cref="LockUserHistory"/>), so recordings for one user take turns across API replicas. Each trim then sees the
/// other's committed entry, so it never deletes an entry that was just searched again, and two trims never wait on
/// each other's rows (no deadlock). The unique (user, query) index keeps a query once even without the lock.
/// <see cref="ClearAsync"/> and the account-deletion purge (<see cref="SearchHistoryPurge"/>) delete many of the
/// user's rows, in an order a trim doesn't share, so they take the lock too: a recording in flight commits first and
/// is deleted with the rest. <see cref="RemoveAsync"/> locks one row, so it can only wait for a recording, never
/// deadlock with one, and the settings row is read by recordings without a lock. The hourly purge
/// (<see cref="SearchHistoryCleanup"/>) takes no user lock and skips rows another transaction holds, so it never
/// waits on a recording, a clear or the account-deletion purge, and none of them can deadlock with it.
/// </remarks>
internal sealed class SearchHistoryStore(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, SearchHistoryOptions options) : ISearchHistory
{
    /// <summary>The user's history lock, held until the transaction ends: commit, rollback or error.</summary>
    internal const string LockUserHistory =
        "SELECT pg_advisory_xact_lock(hashtextextended('engagement.search_history:' || @userId::text, 0))";

    private static readonly JsonSerializerOptions FilterJson = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<RecentSearch>> RecentAsync(Guid userId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = await connection.QueryAsync<HistoryRow>(new CommandDefinition("""
            SELECT id, query_text AS QueryText, locale, locality_id AS LocalityId, filters::text AS FiltersJson,
                   searched_at AS SearchedAtUtc
            FROM engagement.search_history
            WHERE user_id = @userId AND searched_at >= @keptSince
            ORDER BY searched_at DESC, id DESC
            LIMIT @maxEntries
            """, new { userId, keptSince = KeptSince(), maxEntries = options.MaxEntries }, cancellationToken: ct));
        return rows.Select(row => row.ToRecentSearch()).ToList();
    }

    /// <summary>
    /// One transaction: the user's lock, the upsert (skipped while recording is off), then the trim to the newest
    /// entries.
    /// </summary>
    public async Task RememberAsync(SearchToRemember search, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            LockUserHistory, new { search.UserId }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO engagement.search_history
              (id, user_id, query_text, locale, locality_id, filters, searched_at)
            SELECT @id, @userId, @queryText, @locale, @localityId, @filters::jsonb, @searchedAt
            WHERE NOT EXISTS (SELECT 1 FROM engagement.search_history_settings
                              WHERE user_id = @userId AND NOT is_recording_enabled)
            ON CONFLICT (user_id, lower(query_text)) DO UPDATE
              SET query_text = EXCLUDED.query_text, locale = EXCLUDED.locale, locality_id = EXCLUDED.locality_id,
                  filters = EXCLUDED.filters, searched_at = EXCLUDED.searched_at;
            DELETE FROM engagement.search_history
            WHERE id IN (SELECT id FROM engagement.search_history WHERE user_id = @userId
                         ORDER BY searched_at DESC, id DESC OFFSET @maxEntries);
            """, new
        {
            id = ids.NewId(),
            search.UserId,
            search.QueryText,
            search.Locale,
            search.LocalityId,
            filters = search.Filters.Count > 0 ? JsonSerializer.Serialize(search.Filters, FilterJson) : null,
            searchedAt = clock.UtcNow,
            maxEntries = options.MaxEntries
        }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    /// <summary>API-30.7 DELETE all: the user's whole history, after the user's lock.</summary>
    public async Task ClearAsync(Guid userId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            LockUserHistory, new { userId }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM engagement.search_history WHERE user_id = @userId", new { userId }, transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    /// <summary>API-30.7 DELETE one: false when the user has no such entry (another user's id included).</summary>
    public async Task<bool> RemoveAsync(Guid userId, Guid entryId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var removedCount = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM engagement.search_history WHERE id = @entryId AND user_id = @userId",
            new { entryId, userId }, cancellationToken: ct));
        return removedCount > 0;
    }

    /// <summary>Recording is on until the user turns it off.</summary>
    public async Task<SearchHistorySettings> GetSettingsAsync(Guid userId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var isRecordingEnabled = await connection.QuerySingleOrDefaultAsync<bool?>(new CommandDefinition(
            "SELECT is_recording_enabled FROM engagement.search_history_settings WHERE user_id = @userId",
            new { userId }, cancellationToken: ct));
        return new SearchHistorySettings(isRecordingEnabled ?? true);
    }

    /// <summary>Turning recording off keeps the history; the user clears it separately (ENG-02).</summary>
    public async Task<SearchHistorySettings> SaveSettingsAsync(Guid userId, SearchHistorySettings settings,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO engagement.search_history_settings (user_id, is_recording_enabled)
            VALUES (@userId, @isRecordingEnabled)
            ON CONFLICT (user_id) DO UPDATE SET is_recording_enabled = EXCLUDED.is_recording_enabled
            """, new { userId, settings.IsRecordingEnabled }, cancellationToken: ct));
        return settings;
    }

    private DateTimeOffset KeptSince() => clock.UtcNow.AddDays(-options.RetentionDays);

    private sealed record HistoryRow(
        Guid Id, string QueryText, string? Locale, Guid? LocalityId, string? FiltersJson, DateTime SearchedAtUtc)
    {
        // RememberAsync writes an object or SQL null, never JSON null, so an object deserialises to a dictionary.
        public RecentSearch ToRecentSearch() => new(Id, QueryText, Locale, LocalityId,
            FiltersJson is null
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(FiltersJson, FilterJson)!,
            new DateTimeOffset(SearchedAtUtc, TimeSpan.Zero));
    }
}

/// <summary>
/// ARC-04.8 hourly purge of search history older than its retention (03 §3.7, ST-033). Rows a recording, a clear or
/// the account-deletion purge holds are skipped (<c>SKIP LOCKED</c>, CS-45): those deletes remove them, or the next
/// hour does, and expired rows are already hidden from every read.
/// </summary>
public sealed class SearchHistoryCleanup(IClock clock, SearchHistoryOptions options) : IJobHandler
{
    public const string JobTypeName = "engagement.search-history-cleanup";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM engagement.search_history
            WHERE id IN (SELECT id FROM engagement.search_history WHERE searched_at < @keptSince
                         FOR UPDATE SKIP LOCKED)
            """, new { keptSince = clock.UtcNow.AddDays(-options.RetentionDays) }, job.Transaction,
            cancellationToken: ct));
}
