using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-005 (ARC-09.1, 05 §4 log volume): Npgsql logs every SQL command at Information, about 200,000 lines a day per
/// idle worker. Both hosts' shipped settings log it at Warning or above; slow queries show through tracing (ST-082).
/// </summary>
public sealed class ShippedLogLevelTests
{
    [Theory]
    [InlineData("api-appsettings.json")]
    [InlineData("worker-appsettings.json")]
    public void A_host_logs_npgsql_at_warning_or_above(string settingsFile)
    {
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, settingsFile), optional: false)
            .Build();

        var level = Enum.Parse<LogLevel>(settings["Logging:LogLevel:Npgsql"] ?? nameof(LogLevel.Information));

        Assert.True(level >= LogLevel.Warning, $"{settingsFile} logs Npgsql at {level}.");
    }

    [Fact]
    public void The_api_keeps_its_request_lines_and_their_query_strings_out_of_the_log()
    {
        // Security review ST-060 S-11: ASP.NET Core's request logs ("Request starting … ?q=…") are Information, so at
        // Warning no access log keeps a provider's query string (a search for an offer, a SKU).
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "api-appsettings.json"), optional: false)
            .Build();

        Assert.Equal(nameof(LogLevel.Warning), settings["Logging:LogLevel:Microsoft.AspNetCore"]);
    }
}
