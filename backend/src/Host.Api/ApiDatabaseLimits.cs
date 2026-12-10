using Npgsql;

namespace ItsNearby.Api;

/// <summary>
/// The limits one API process keeps to on the database (DEC-025 item 2; build defaults, provisional).
/// <para><c>Database:MaxPoolSize</c>: the connections it opens at most. Postgres refuses connections past its
/// <c>max_connections</c>, which every API server and the worker share; and with many more statements running than it
/// has cores, each takes longer and none finish sooner. Past the limit a request waits for a connection, in the order
/// they came.</para>
/// <para><c>Database:CommandTimeoutSeconds</c>: how long a statement may keep its request waiting for the server's next
/// answer (Npgsql starts the time again with each read). Search and a few others cancel theirs sooner, but Npgsql
/// ignores a cancel until a reused connection has answered its reset. A connection that has stopped answering would
/// therefore hold its request for Npgsql's 30 s.</para>
/// </summary>
internal static class ApiDatabaseLimits
{
    private const int DefaultMaxPoolSize = 20;
    private const int DefaultCommandTimeoutSeconds = 5;

    /// <summary>The connection string with these limits, in place of any of its own.</summary>
    /// <exception cref="InvalidOperationException">A limit is under 1: the API doesn't start.</exception>
    public static string Apply(string connectionString, IConfiguration configuration) =>
        new NpgsqlConnectionStringBuilder(connectionString)
        {
            MaxPoolSize = Read(configuration, "Database:MaxPoolSize", DefaultMaxPoolSize),
            CommandTimeout = Read(configuration, "Database:CommandTimeoutSeconds", DefaultCommandTimeoutSeconds)
        }.ConnectionString;

    private static int Read(IConfiguration configuration, string setting, int defaultLimit)
    {
        var limit = configuration.GetValue(setting, defaultLimit);
        return limit > 0 ? limit : throw new InvalidOperationException($"{setting} must be greater than 0.");
    }
}
