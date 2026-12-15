using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// One PostGIS container per test run, with every migration from infra/db/migrations applied.
/// Uses the same image as infra/docker-compose.yml, so tests see the production extensions (PostGIS, pg_trgm, unaccent).
/// Requires Docker. CI runs these on every pull request.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string PostgisImage = "postgis/postgis:16-3.4";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(PostgisImage).Build();

    public string ConnectionString => _container.GetConnectionString();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public static string MigrationsDirectory { get; } = FindMigrationsDirectory();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        DataSource = NpgsqlDataSource.Create(ConnectionString);
        await new SqlMigrator(DataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(MigrationsDirectory);
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await _container.DisposeAsync();
    }

    /// <summary>Runs a shell command beside Postgres, for what SQL can't do: stopping one of its processes.</summary>
    public async Task RunInContainerAsync(string command)
    {
        var result = await _container.ExecAsync(["bash", "-c", command]);
        Assert.True(result.ExitCode == 0, $"{command}: {result.Stderr}");
    }

    private static string FindMigrationsDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "infra", "db", "migrations");
            if (Directory.Exists(candidate))
                return candidate;
        }

        throw new DirectoryNotFoundException("infra/db/migrations was not found above the test output directory.");
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Postgres";
}
