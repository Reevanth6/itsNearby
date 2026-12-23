using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// ADR-07's alert at 80 % (ST-094 design §5): the share of today's codes already sent, by channel, 0 when none. The cap
/// is the row's own, as the API counted against it, so the worker holds no copy of the setting. Read through the
/// table's primary key (day, channel). A cap lowered below today's count shows in the API's refusal counter instead.
/// </summary>
public sealed class OtpDailyCapGauge : IDatabaseGaugeSource
{
    public const string UsedRatio = "otp_daily_sends_used_ratio";

    public string Name => "otp-daily-cap";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
        [new(UsedRatio, "1", "Codes sent today over the daily cap, by channel (ADR-07).")];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        var used = (await connection.QueryAsync<Usage>(new CommandDefinition("""
            SELECT channel, sends::float8 / daily_cap AS ratio FROM identity.otp_daily_sends
            WHERE day = (@now AT TIME ZONE 'Asia/Kolkata')::date
            """, new { now }, transaction, cancellationToken: ct))).ToDictionary(row => row.Channel, row => row.Ratio);
        return OtpChannels.All.Select(channel => GaugeReading.Of(UsedRatio, used.GetValueOrDefault(channel),
            MetricTags.Of(OtpMetrics.ChannelTag, channel.ToLowerInvariant()))).ToList();
    }

    private sealed record Usage(string Channel, double Ratio);
}
