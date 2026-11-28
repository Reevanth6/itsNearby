using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class MigrationTests(PostgresFixture database)
{
    [Fact]
    public async Task Every_migration_file_is_applied_once_in_order()
    {
        // ARC-08.4: forward-only, ordered, recorded in platform.schema_migrations.
        var expectedNames = Directory.GetFiles(PostgresFixture.MigrationsDirectory, "*.sql")
            .Select(path => Path.GetFileName(path))
            .Order(StringComparer.Ordinal)
            .ToList();

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var appliedNames = (await connection.QueryAsync<string>(
            "SELECT name FROM platform.schema_migrations ORDER BY name")).ToList();

        Assert.Equal(expectedNames, appliedNames);
    }

    [Fact]
    public async Task Running_the_migrator_again_applies_nothing_new()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var countBefore = await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.schema_migrations");

        await new SqlMigrator(database.DataSource, NullLogger<SqlMigrator>.Instance)
            .MigrateAsync(PostgresFixture.MigrationsDirectory);

        var countAfter = await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.schema_migrations");
        Assert.Equal(countBefore, countAfter);
    }

    [Theory]
    [InlineData("postgis")]
    [InlineData("pg_trgm")]
    [InlineData("unaccent")]
    [InlineData("citext")]
    public async Task Required_extensions_are_installed(string extensionName)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var isInstalled = await connection.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = @extensionName)", new { extensionName });

        Assert.True(isInstalled);
    }

    [Fact]
    public async Task Outbox_writer_stores_the_event_inside_the_callers_transaction()
    {
        // ARC-04.1
        var aggregateId = Guid.CreateVersion7();
        var correlationId = Guid.CreateVersion7();
        var writer = new OutboxWriter(new ItsNearby.SharedKernel.UuidV7Generator());
        await using var connection = await database.DataSource.OpenConnectionAsync();

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await writer.WriteAsync(connection, transaction, "TestRolledBack", "Test", aggregateId,
                new { value = 1 }, correlationId);
            await transaction.RollbackAsync();
        }
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await writer.WriteAsync(connection, transaction, "TestCommitted", "Test", aggregateId,
                new { value = 2 }, correlationId, actorUserId: aggregateId, version: 2);
            await transaction.CommitAsync();
        }

        var rows = (await connection.QueryAsync<(string Type, short Version, string Payload, Guid? ActorUserId)>(
            "SELECT type, version, payload::text, actor_user_id FROM platform.outbox_events WHERE aggregate_id = @aggregateId",
            new { aggregateId })).ToList();
        var row = Assert.Single(rows);
        Assert.Equal("TestCommitted", row.Type);
        Assert.Equal(2, row.Version);
        Assert.Contains("\"value\": 2", row.Payload);
        Assert.Equal(aggregateId, row.ActorUserId);
    }
}
