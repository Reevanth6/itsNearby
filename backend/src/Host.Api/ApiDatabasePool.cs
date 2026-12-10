using Npgsql;

namespace ItsNearby.Api;

/// <summary>
/// How many database connections one API process opens at most (<c>Database:MaxPoolSize</c>, DEC-025 item 2; build
/// default, provisional). Postgres refuses connections past its <c>max_connections</c>, which every API server and the
/// worker share; and with many more statements running than it has cores, each takes longer and none finish sooner.
/// Past the limit a request waits for a connection, in the order they came.
/// </summary>
internal static class ApiDatabasePool
{
    private const string MaxPoolSizeSetting = "Database:MaxPoolSize";
    private const int DefaultMaxPoolSize = 20;

    /// <summary>The connection string with this limit, in place of any of its own.</summary>
    /// <exception cref="InvalidOperationException">The limit is under 1: the API doesn't start.</exception>
    public static string Limit(string connectionString, IConfiguration configuration)
    {
        var maxPoolSize = configuration.GetValue(MaxPoolSizeSetting, DefaultMaxPoolSize);
        if (maxPoolSize <= 0) throw new InvalidOperationException($"{MaxPoolSizeSetting} must be greater than 0.");
        return new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = maxPoolSize }.ConnectionString;
    }
}
