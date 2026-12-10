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
        await InFreshDatabaseAsync(async connectionString =>
        {
            await using var freshDataSource = NpgsqlDataSource.Create(connectionString);
            await MigrateAsync(freshDataSource);

            await using var connection = await freshDataSource.OpenConnectionAsync();
            var slug = await connection.ExecuteScalarAsync<object>(
                "SELECT slug FROM taxonomy.categories ORDER BY slug LIMIT 1");

            Assert.IsType<string>(slug);
        });
    }

    [Fact]
    public async Task Sessions_of_the_data_source_that_migrated_run_without_jit_compilation()
    {
        // ST-032, ADR-16: a 43 ms search query took 1.7 s, nearly all of it compiling. The setting is a database
        // default, and a session keeps the defaults it started with. With one connection in the pool, the next
        // session handed out is the one that applied 0020 unless the migrator closed it.
        await InFreshDatabaseAsync(async connectionString =>
        {
            var poolOfOneConnection = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1 };
            await using var freshDataSource = NpgsqlDataSource.Create(poolOfOneConnection.ConnectionString);
            await MigrateAsync(freshDataSource);

            await using var connection = await freshDataSource.OpenConnectionAsync();

            Assert.Equal("off", await connection.ExecuteScalarAsync<string>("SELECT current_setting('jit')"));
        });
    }

    [Fact]
    public async Task A_migration_may_take_longer_than_the_command_timeout()
    {
        // DEC-025 item 2: the API gives its statements little time, and migrates on start over the same connections.
        await InFreshDatabaseAsync(async connectionString =>
        {
            var directory = Directory.CreateTempSubdirectory("itsnearby-slow-migration-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "0001_slow.sql"), "SELECT pg_sleep(3);");
                var impatient = new NpgsqlConnectionStringBuilder(connectionString) { CommandTimeout = 2 };
                await using var dataSource = NpgsqlDataSource.Create(impatient.ConnectionString);

                await new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(directory.FullName);

                await using var connection = await dataSource.OpenConnectionAsync();
                Assert.Equal("0001_slow.sql",
                    await connection.ExecuteScalarAsync<string>("SELECT name FROM platform.schema_migrations"));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        });
    }

    private static Task MigrateAsync(NpgsqlDataSource dataSource) =>
        new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(PostgresFixture.MigrationsDirectory);

    /// <summary>Runs <paramref name="test"/> against a new, empty database, dropped afterwards.</summary>
    private async Task InFreshDatabaseAsync(Func<string, Task> test)
    {
        var freshDatabaseName = $"fresh_{Guid.CreateVersion7():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE {freshDatabaseName}");
        try
        {
            await test(ConnectionStringFor(freshDatabaseName));
        }
        finally
        {
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {freshDatabaseName} WITH (FORCE)");
        }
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
