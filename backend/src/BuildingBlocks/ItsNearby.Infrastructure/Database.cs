using System.Globalization;
using System.Text.Json;
using Dapper;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;

using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Infrastructure;

public interface IDbConnectionFactory
{
    Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default);
}

public sealed class NpgsqlConnectionFactory(NpgsqlDataSource dataSource) : IDbConnectionFactory
{
    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default) =>
        await dataSource.OpenConnectionAsync(ct);
}

/// <summary>
/// Applies ordered, forward-only SQL files from infra/db/migrations (ARC-08.4: additive, expand/contract).
/// Each file runs once in its own transaction and is recorded in platform.schema_migrations. A file may take as long
/// as it needs (0025 rewrites the search documents), but waits only <see cref="LockWait"/> for a lock.
/// Per-module EF Core migrations can take over once module entities exist.
/// </summary>
public sealed class SqlMigrator(NpgsqlDataSource dataSource, ILogger<SqlMigrator> logger)
{
    private static readonly TimeSpan ShortestLockWait = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan LongestLockWait = TimeSpan.FromMilliseconds(int.MaxValue);
    private readonly TimeSpan _lockWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a file's statement waits for a lock before the file fails, to be applied by the next run. While it
    /// waits, every later query of that table waits behind it (CS-44). A file may set its own with
    /// <c>SET LOCAL lock_timeout</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Under 1 ms, which Postgres would read as no limit, or over 2147483647 ms (about 24.8 days), the most Postgres
    /// accepts.
    /// </exception>
    public TimeSpan LockWait
    {
        get => _lockWait;
        init => _lockWait = value >= ShortestLockWait && value <= LongestLockWait
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value,
                $"A lock wait is from 1 ms to {int.MaxValue} ms.");
    }

    public async Task MigrateAsync(string migrationsDirectory, CancellationToken ct = default)
    {
        var appliedNowCount = await ApplyPendingMigrationsAsync(migrationsDirectory, ct);
        if (appliedNowCount == 0) return;

        // BUG-002: the first connection cached the type catalogue before these migrations created
        // types (citext, enums, PostGIS types). Reload it, or reads of those columns fail until restart.
        await dataSource.ReloadTypesAsync(ct);
        // ADR-16: sessions opened before a migration keep the database defaults they started with (a pooled
        // connection's reset restores them), so close them all; new ones start with the migrated defaults.
        dataSource.Clear();
    }

    /// <summary>Applies the files not yet recorded, each in its own transaction; returns how many it applied.</summary>
    private async Task<int> ApplyPendingMigrationsAsync(string migrationsDirectory, CancellationToken ct)
    {
        // Returned to the pool before MigrateAsync reloads types and clears the pool, which then closes it too.
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "CREATE SCHEMA IF NOT EXISTS platform; " +
            "CREATE TABLE IF NOT EXISTS platform.schema_migrations (" +
            "name text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now());", cancellationToken: ct));
        var applied = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT name FROM platform.schema_migrations", cancellationToken: ct))).ToHashSet();
        var appliedNowCount = 0;

        foreach (var file in Directory.GetFiles(migrationsDirectory, "*.sql").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (applied.Contains(name)) continue;
            logger.LogInformation("Applying migration {Migration}", name);
            await ApplyAsync(connection, file, name, ct);
            appliedNowCount++;
        }

        return appliedNowCount;
    }

    /// <summary>One file and its record, in one transaction.</summary>
    private async Task ApplyAsync(NpgsqlConnection connection, string file, string name, CancellationToken ct)
    {
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // For this transaction only (the third argument), as SET LOCAL, which takes no parameter.
        var lockWaitMs = ((long)LockWait.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
        await connection.ExecuteAsync(new CommandDefinition(
            "SELECT set_config('lock_timeout', @lockWaitMs, true)", new { lockWaitMs }, transaction,
            cancellationToken: ct));
        // No time limit (0), whatever the data source's: a file may rewrite a large table or build its indexes.
        // NoCache: Dapper would keep each file's text, hundreds of kB, for the life of the process (CS-42).
        await connection.ExecuteAsync(new CommandDefinition(await File.ReadAllTextAsync(file, ct),
            transaction: transaction, commandTimeout: 0, flags: CommandFlags.NoCache, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO platform.schema_migrations(name) VALUES (@name)", new { name }, transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }
}

/// <summary>Writes outbox rows inside the caller's transaction (ARC-04.1).</summary>
public sealed class OutboxWriter(IIdGenerator ids)
{
    // Event payloads use the API's camelCase field names (03 §5 EVT-xx), so consumers see one naming style.
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public Task WriteAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string type, string aggregateType,
        Guid aggregateId, object payload, Guid correlationId, Guid? actorUserId = null, int version = 1) =>
        conn.ExecuteAsync(
            "INSERT INTO platform.outbox_events " +
            "(id, type, version, aggregate_type, aggregate_id, payload, correlation_id, actor_user_id, traceparent) " +
            "VALUES (@id, @type, @version, @aggregateType, @aggregateId, @payload::jsonb, @correlationId, " +
            "@actorUserId, @traceparent)",
            new
            {
                id = ids.NewId(),
                type,
                version = (short)version,
                aggregateType,
                aggregateId,
                payload = JsonSerializer.Serialize(payload, PayloadJson),
                correlationId,
                actorUserId,
                // ST-082: the worker's span links back to the request that wrote the event.
                traceparent = TraceContexts.Current()
            }, tx);
}
