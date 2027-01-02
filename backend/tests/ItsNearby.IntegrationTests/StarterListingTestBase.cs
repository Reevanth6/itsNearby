using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>One place for a test's map file: a bakery in Koramangala unless the test says otherwise.</summary>
internal sealed record TestPlace(long Id, string Name, double Lat = TestPlace.KoramangalaLat,
    double Lon = TestPlace.KoramangalaLon)
{
    public const double KoramangalaLat = 12.9352, KoramangalaLon = 77.6245;

    public string Kind { get; init; } = "bakery";
    public string? NameKn { get; init; }
    public string? Street { get; init; }
    public string Edited { get; init; } = "2026-05-01T10:00:00Z";

    /// <summary>As the map's server writes it, with a phone and who edited it, neither of which we may keep.</summary>
    public object ToElement()
    {
        var tags = new Dictionary<string, string>
        {
            ["shop"] = Kind, ["name"] = Name, ["phone"] = StarterListingTestBase.PhoneOnTheMap
        };
        if (NameKn is not null) tags["name:kn"] = NameKn;
        if (Street is not null) tags["addr:street"] = Street;
        return new { type = "node", id = Id, lat = Lat, lon = Lon, timestamp = Edited, user = "mapper-of-it", tags };
    }
}

/// <summary>
/// ST-083: map files and the <c>starter-listings</c> command on the shared test database. A read ends every listing
/// whose place its file lacks, so each test starts with none and takes its own away.
/// </summary>
public abstract class StarterListingTestBase(PostgresFixture database) : IAsyncLifetime
{
    internal const string PhoneOnTheMap = "+919876501234";

    /// <summary>32 bytes, for the hashes of removed shops in these tests alone.</summary>
    internal static readonly byte[] RemovalKey = SHA256.HashData("starter-removals-test-key"u8);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("starter-listings-");

    protected PostgresFixture Database => database;

    public Task InitializeAsync() => ClearAsync();

    public async Task DisposeAsync()
    {
        await ClearAsync();
        _folder.Delete(recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Writes a map file with these places; returns its path.</summary>
    internal string MapFile(params TestPlace[] places)
    {
        var path = Path.Combine(_folder.FullName, $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            version = 0.6, osm3s = new { timestamp_osm_base = "2027-01-01T05:31:37Z" },
            elements = places.Select(place => place.ToElement())
        }));
        return path;
    }

    internal static string HashOf(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>Stores a map file with these places, and asserts that it went through; returns the output.</summary>
    internal async Task<string> StoreAsync(params TestPlace[] places)
    {
        var path = MapFile(places);
        var (code, output) = await RunAsync(["starter-listings", "read", path, "--confirm", HashOf(path)]);
        Assert.True(code == 0, output);
        return output;
    }

    internal async Task<(int Code, string Output)> RunAsync(string[] args, IIdGenerator? ids = null,
        bool hasRemovalKey = true, CancellationToken ct = default)
    {
        await using var services = Services(ids, hasRemovalKey);
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var code = await StarterListingCli.RunAsync(services, args, output, ct);
        return (code, output.ToString());
    }

    /// <summary>The worker's services for the command, as Program registers them.</summary>
    internal ServiceProvider Services(IIdGenerator? ids = null, bool hasRemovalKey = true)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{StarterRemovalKeys.Section}:1"] = hasRemovalKey ? Convert.ToBase64String(RemovalKey) : null
        }.Where(setting => setting.Value is not null)).Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDbConnectionFactory>(new NpgsqlConnectionFactory(database.DataSource))
            .AddSingleton(ids ?? new UuidV7Generator())
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton(TestAudit.Log)
            .AddSingleton<OutboxWriter>();
        TaxonomyModule.RegisterCatalog(services, configuration);
        ProviderModule.RegisterStarterListings(services, configuration);
        return services.BuildServiceProvider();
    }

    internal async Task SwitchAsync(bool isShown) => await ExecuteAsync("""
        INSERT INTO provider.starter_listing_switch (is_shown, decision, changed_at)
        VALUES (@isShown, 'DEC-124', now())
        ON CONFLICT (is_only_row) DO UPDATE SET is_shown = excluded.is_shown
        """, new { isShown });

    /// <summary>The business that stands for a place on the map.</summary>
    internal Task<Guid> BusinessOfAsync(long mapId) => ScalarAsync<Guid>(
        "SELECT business_id FROM provider.starter_places WHERE map_id = @mapId", new { mapId });

    /// <summary>"OUTCOME|RULE" of a place, or null when we have no row of it.</summary>
    internal Task<string?> PlaceAsync(long mapId) => ScalarAsync<string?>(
        "SELECT concat_ws('|', outcome, rule) FROM provider.starter_places WHERE map_id = @mapId", new { mapId });

    internal Task OpenClaimAsync(Guid businessId, string status = "SUBMITTED") => ExecuteAsync("""
        INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
        VALUES (@id, @businessId, @claimant, 'CLAIM_EXISTING', 'OWNER', @status)
        """, new { id = Guid.CreateVersion7(), businessId, claimant = Guid.CreateVersion7(), status });

    internal async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    internal async Task<T> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }

    // Histories are append-only, so they go with the triggers off, for this transaction alone (SET LOCAL).
    private async Task ClearAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("""
            SET LOCAL session_replication_role = replica;
            CREATE TEMP TABLE starter_business ON COMMIT DROP AS
              SELECT DISTINCT branch.business_id AS id FROM provider.branches branch
              JOIN provider.businesses business ON business.id = branch.business_id
              WHERE branch.location_source = 'OSM' OR business.slug = 'st083-joined';
            DELETE FROM provider.starter_places;
            DELETE FROM provider.starter_reads;
            DELETE FROM provider.starter_removals;
            DELETE FROM provider.starter_listing_switch;
            DELETE FROM provider.claim_status_history WHERE claim_id IN (
              SELECT claim.id FROM provider.claims claim
              JOIN starter_business ON starter_business.id = claim.business_id);
            DELETE FROM provider.claims WHERE business_id IN (SELECT id FROM starter_business);
            DELETE FROM provider.business_status_history WHERE business_id IN (SELECT id FROM starter_business);
            DELETE FROM provider.branches WHERE business_id IN (SELECT id FROM starter_business);
            DELETE FROM provider.business_categories WHERE business_id IN (SELECT id FROM starter_business);
            DELETE FROM provider.businesses WHERE id IN (SELECT id FROM starter_business);
            """, transaction: transaction);
        await transaction.CommitAsync();
    }
}
