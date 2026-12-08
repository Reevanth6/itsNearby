using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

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

    [Fact]
    public async Task Types_created_by_migrations_are_readable_through_the_same_data_source()
    {
        // BUG-002 (ARC-08.4, API-20.6): the API migrates on start with the data source it then serves from.
        // Its first connection cached the type catalogue before 0001 created citext, so reading
        // taxonomy.categories.slug failed ("DataTypeName '-.-'") until the API restarted.
        var freshDatabaseName = $"fresh_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {freshDatabaseName}");
        try
        {
            object? slug;
            await using (var freshDataSource = NpgsqlDataSource.Create(ConnectionStringFor(freshDatabaseName)))
            {
                await new SqlMigrator(freshDataSource, NullLogger<SqlMigrator>.Instance)
                    .MigrateAsync(PostgresFixture.MigrationsDirectory);

                await using var connection = await freshDataSource.OpenConnectionAsync();
                slug = await connection.ExecuteScalarAsync<object>(
                    "SELECT slug FROM taxonomy.categories ORDER BY slug LIMIT 1");
            }

            Assert.IsType<string>(slug);
        }
        finally
        {
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {freshDatabaseName} WITH (FORCE)");
        }
    }

    [Fact]
    public async Task New_sessions_run_without_jit_compilation()
    {
        // ST-032, ADR-16: compiling took 1.7 s of a 43 ms search query. A database default, so a session opened
        // after the migration (here a new data source, not one pooled before it) starts with JIT off.
        await using var freshSessions = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = false }.ConnectionString);
        await using var connection = await freshSessions.OpenConnectionAsync();

        Assert.Equal("off", await connection.ExecuteScalarAsync<string>("SELECT current_setting('jit')"));
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql);
    }

    private string ConnectionStringFor(string databaseName) =>
        new NpgsqlConnectionStringBuilder(database.ConnectionString) { Database = databaseName }.ConnectionString;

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
