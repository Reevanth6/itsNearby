using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.ApiTests;

/// <summary>DEC-025 item 2: the API limits its database connections and the time of each statement.</summary>
public sealed class ApiDatabaseLimitsTests
{
    [Fact]
    public async Task The_api_opens_at_most_10_connections_and_gives_a_statement_5_seconds_unless_configured()
    {
        // 10: the smallest pool that answered as many searches as 16, 20 and 30 did (DEC-025, measured 2026-12-12).
        await using var byDefault = new ApiFactory();
        await using var configured = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["Database:MaxPoolSize"] = "7",
            ["Database:CommandTimeoutSeconds"] = "9"
        });

        Assert.Equal((10, 5), LimitsOf(byDefault));
        Assert.Equal((7, 9), LimitsOf(configured));
    }

    [Fact]
    public async Task The_settings_replace_the_limits_in_the_connection_string()
    {
        // One place to look for them: the connection string is a secret, and each environment has its own.
        await using var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] =
                $"{ApiFactory.UnreachableDatabase};Maximum Pool Size=50;Command Timeout=60"
        });

        Assert.Equal((10, 5), LimitsOf(factory));
    }

    [Theory]
    [InlineData("Database:MaxPoolSize")]
    [InlineData("Database:CommandTimeoutSeconds")] // Npgsql reads 0 as no limit
    public void Api_refuses_to_start_with_an_unusable_limit(string setting)
    {
        using var factory = new ApiFactory(settings: new Dictionary<string, string?> { [setting] = "0" });

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal($"{setting} must be greater than 0.", exception.Message);
    }

    private static (int MaxPoolSize, int CommandTimeoutSeconds) LimitsOf(ApiFactory factory)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(
            factory.Services.GetRequiredService<NpgsqlDataSource>().ConnectionString);
        return (connectionString.MaxPoolSize, connectionString.CommandTimeout);
    }
}
