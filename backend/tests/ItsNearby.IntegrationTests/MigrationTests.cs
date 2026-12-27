using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed partial class MigrationTests(PostgresFixture database)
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
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            await WriteAsync(directory, "0001_slow.sql", "SELECT pg_sleep(3);");
            var impatient = new NpgsqlConnectionStringBuilder(connectionString) { CommandTimeout = 2 };
            await using var dataSource = NpgsqlDataSource.Create(impatient.ConnectionString);

            await new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(directory.FullName);

            await using var connection = await dataSource.OpenConnectionAsync();
            Assert.Equal(["0001_slow.sql"], await AppliedAsync(connection));
        });
    }

    [Fact]
    public async Task A_file_waits_30_seconds_for_a_lock_unless_it_sets_its_own_wait()
    {
        // ARC-08.4, CS-44: a file has no time limit, so without a limit on this wait it could wait for a lock without
        // end, and every later query of that table would queue behind it. Each file starts with the migrator's wait.
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            const string keepLockWait =
                "INSERT INTO public.lock_waits (lock_wait) SELECT current_setting('lock_timeout');";
            await WriteAsync(directory, "0001_default.sql", "CREATE TABLE public.lock_waits "
                + $"(position int GENERATED ALWAYS AS IDENTITY, lock_wait text); {keepLockWait}");
            await WriteAsync(directory, "0002_own.sql", $"SET LOCAL lock_timeout = '2s'; {keepLockWait}");
            await WriteAsync(directory, "0003_default_again.sql", keepLockWait);
            await using var dataSource = NpgsqlDataSource.Create(connectionString);

            await new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(directory.FullName);

            await using var connection = await dataSource.OpenConnectionAsync();
            Assert.Equal(["30s", "2s", "30s"],
                await connection.QueryAsync<string>("SELECT lock_wait FROM public.lock_waits ORDER BY position"));
        });
    }

    [Fact]
    public async Task The_longest_lock_wait_reaches_postgres_to_the_millisecond()
    {
        // Postgres keeps this wait in an int of milliseconds. The longest one the migrator accepts must be one
        // Postgres takes, or every file would fail, and it must arrive whole: a rounded one would be another wait.
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            await WriteAsync(directory, "0001_longest.sql",
                "CREATE TABLE public.lock_waits AS SELECT current_setting('lock_timeout') AS lock_wait;");
            await using var dataSource = NpgsqlDataSource.Create(connectionString);
            var migrator = new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance)
            {
                LockWait = TimeSpan.FromMilliseconds(int.MaxValue)
            };

            await migrator.MigrateAsync(directory.FullName);

            await using var connection = await dataSource.OpenConnectionAsync();
            Assert.Equal(["2147483647ms"],
                await connection.QueryAsync<string>("SELECT lock_wait FROM public.lock_waits"));
        });
    }

    [Fact]
    public async Task A_file_that_cannot_get_its_lock_fails_and_the_next_run_applies_it()
    {
        // CS-48: a reader holds the table here, as a long report would.
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            await WriteAsync(directory, "0001_table.sql", "CREATE TABLE public.held (id int);");
            await using var dataSource = NpgsqlDataSource.Create(connectionString);
            var migrator = new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance)
            {
                LockWait = TimeSpan.FromMilliseconds(300)
            };
            await migrator.MigrateAsync(directory.FullName);
            await WriteAsync(directory, "0002_column.sql", "ALTER TABLE public.held ADD COLUMN name text;");
            await using var reader = await dataSource.OpenConnectionAsync();

            PostgresException refused;
            await using (var reading = await reader.BeginTransactionAsync())
            {
                await reader.ExecuteAsync("LOCK TABLE public.held IN ACCESS SHARE MODE", transaction: reading);
                // The wait keeps a migrator without the limit from hanging the test run.
                refused = await Assert.ThrowsAsync<PostgresException>(
                    () => migrator.MigrateAsync(directory.FullName).WaitAsync(TimeSpan.FromSeconds(20)));
            }
            var appliedAfterRefusal = await AppliedAsync(reader);
            await migrator.MigrateAsync(directory.FullName);

            Assert.Equal(PostgresErrorCodes.LockNotAvailable, refused.SqlState);
            Assert.Equal(["0001_table.sql"], appliedAfterRefusal);
            Assert.Equal(["0001_table.sql", "0002_column.sql"], await AppliedAsync(reader));
        });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(TimeSpan.TicksPerMillisecond - 1)]
    [InlineData((int.MaxValue + 1L) * TimeSpan.TicksPerMillisecond)]
    public void A_lock_wait_postgres_would_not_keep_is_refused(long ticks)
    {
        // Postgres counts the wait in whole milliseconds, reads 0 as no limit and refuses more than an int holds.
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => MigratorWaiting(TimeSpan.FromTicks(ticks)));

        Assert.StartsWith("A lock wait is from 1 ms to 2147483647 ms.", exception.Message);
    }

    [Theory]
    [InlineData(TimeSpan.TicksPerMillisecond)]
    [InlineData(int.MaxValue * TimeSpan.TicksPerMillisecond)]
    public void The_shortest_and_the_longest_lock_wait_are_kept(long ticks)
    {
        Assert.Equal(TimeSpan.FromTicks(ticks), MigratorWaiting(TimeSpan.FromTicks(ticks)).LockWait);
    }

    [Fact]
    public async Task The_text_of_a_file_is_not_kept_in_memory_once_it_has_run()
    {
        // CS-42: Dapper keeps every statement it has run for the life of the process, and one seed file is 211 kB.
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            var marker = $"marker_{Guid.CreateVersion7():N}";
            await WriteAsync(directory, "0001_marked.sql", $"SELECT 1 AS {marker};");
            await using var dataSource = NpgsqlDataSource.Create(connectionString);

            await new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(directory.FullName);

            Assert.DoesNotContain(SqlMapper.GetCachedSQL(), cached => cached.Item2.Contains(marker));
        });
    }

    private SqlMigrator MigratorWaiting(TimeSpan lockWait) =>
        new(database.DataSource, NullLogger<SqlMigrator>.Instance) { LockWait = lockWait };

    private static Task MigrateAsync(NpgsqlDataSource dataSource) =>
        new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(PostgresFixture.MigrationsDirectory);

    private static async Task<List<string>> AppliedAsync(NpgsqlConnection connection) =>
        (await connection.QueryAsync<string>("SELECT name FROM platform.schema_migrations ORDER BY name")).ToList();

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string sql) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), sql);

    /// <summary>
    /// Runs <paramref name="test"/> against a new, empty database, with an empty folder for its own migration files.
    /// </summary>
    private Task WithOwnMigrationsAsync(Func<string, DirectoryInfo, Task> test) =>
        InFreshDatabaseAsync(async connectionString =>
        {
            var directory = Directory.CreateTempSubdirectory("itsnearby-migrations-");
            try
            {
                await test(connectionString, directory);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        });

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
