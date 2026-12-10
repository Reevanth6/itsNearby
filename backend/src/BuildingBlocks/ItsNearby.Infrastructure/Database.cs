using System.Text.Json;
using Dapper;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;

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
/// Each file runs once in its own transaction and is recorded in platform.schema_migrations.
/// Per-module EF Core migrations can take over once module entities exist.
/// </summary>
public sealed class SqlMigrator(NpgsqlDataSource dataSource, ILogger<SqlMigrator> logger)
{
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
        await connection.ExecuteAsync(
            "CREATE SCHEMA IF NOT EXISTS platform; " +
            "CREATE TABLE IF NOT EXISTS platform.schema_migrations (" +
            "name text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now());");
        var applied =
            (await connection.QueryAsync<string>("SELECT name FROM platform.schema_migrations")).ToHashSet();
        var appliedNowCount = 0;

        foreach (var file in Directory.GetFiles(migrationsDirectory, "*.sql").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (applied.Contains(name)) continue;
            logger.LogInformation("Applying migration {Migration}", name);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            // No time limit (0), whatever the data source's: a file may build an index over a large table.
            await connection.ExecuteAsync(await File.ReadAllTextAsync(file, ct), transaction: transaction,
                commandTimeout: 0);
            await connection.ExecuteAsync(
                "INSERT INTO platform.schema_migrations(name) VALUES (@name)", new { name }, transaction);
            await transaction.CommitAsync(ct);
            appliedNowCount++;
        }

        return appliedNowCount;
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
            "(id, type, version, aggregate_type, aggregate_id, payload, correlation_id, actor_user_id) " +
            "VALUES (@id, @type, @version, @aggregateType, @aggregateId, @payload::jsonb, @correlationId, @actorUserId)",
            new
            {
                id = ids.NewId(),
                type,
                version = (short)version,
                aggregateType,
                aggregateId,
                payload = JsonSerializer.Serialize(payload, PayloadJson),
                correlationId,
                actorUserId
            }, tx);
}
