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
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            "CREATE SCHEMA IF NOT EXISTS platform; " +
            "CREATE TABLE IF NOT EXISTS platform.schema_migrations (" +
            "name text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now());");
        var applied = (await conn.QueryAsync<string>("SELECT name FROM platform.schema_migrations")).ToHashSet();
        var appliedNowCount = 0;

        foreach (var file in Directory.GetFiles(migrationsDirectory, "*.sql").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (applied.Contains(name)) continue;
            logger.LogInformation("Applying migration {Migration}", name);
            await using var tx = await conn.BeginTransactionAsync(ct);
            await conn.ExecuteAsync(await File.ReadAllTextAsync(file, ct), transaction: tx);
            await conn.ExecuteAsync("INSERT INTO platform.schema_migrations(name) VALUES (@name)", new { name }, tx);
            await tx.CommitAsync(ct);
            appliedNowCount++;
        }

        // BUG-002: the first connection cached the type catalogue before these migrations created
        // types (citext, enums, PostGIS types). Reload it, or reads of those columns fail until restart.
        // ADR-16: sessions opened before a migration keep the database defaults they started with (a pooled
        // connection's reset restores them), so close them all; new ones start with the migrated defaults.
        if (appliedNowCount > 0)
        {
            await dataSource.ReloadTypesAsync(ct);
            dataSource.Clear();
        }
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
