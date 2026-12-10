using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.ApiTests;

/// <summary>DEC-025 item 2: the API opens a limited number of database connections.</summary>
public sealed class ApiDatabasePoolTests
{
    [Fact]
    public async Task The_api_opens_at_most_20_connections_unless_configured()
    {
        await using var byDefault = new ApiFactory();
        await using var configured = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["Database:MaxPoolSize"] = "7"
        });

        Assert.Equal((20, 7), (MaxPoolSizeOf(byDefault), MaxPoolSizeOf(configured)));
    }

    [Fact]
    public async Task The_setting_replaces_a_limit_in_the_connection_string()
    {
        // One place to look for it: the connection string is a secret, and each environment has its own.
        await using var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = $"{ApiFactory.UnreachableDatabase};Maximum Pool Size=50"
        });

        Assert.Equal(20, MaxPoolSizeOf(factory));
    }

    [Fact]
    public void Api_refuses_to_start_with_an_unusable_limit()
    {
        using var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["Database:MaxPoolSize"] = "0"
        });

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal("Database:MaxPoolSize must be greater than 0.", exception.Message);
    }

    private static int MaxPoolSizeOf(ApiFactory factory) => new NpgsqlConnectionStringBuilder(
        factory.Services.GetRequiredService<NpgsqlDataSource>().ConnectionString).MaxPoolSize;
}
