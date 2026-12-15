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
}
