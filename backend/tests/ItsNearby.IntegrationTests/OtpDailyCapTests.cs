using System.Diagnostics.Metrics;
using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using ItsNearby.UnitTests;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ADR-07's daily cap on sign-in codes, all phones together (ST-094 design §4, §5): the last one, the refusal, two at
/// once, a new day in India, a raise, and what the worker's gauge reads. Each test has days of its own, as the count is
/// one row a day for the whole database.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OtpDailyCapTests(PostgresFixture database)
{
    private static int _nextDay;

    [Fact]
    public async Task The_code_after_the_last_of_the_day_is_refused_and_nothing_is_sent_or_kept()
    {
        await using var host = HostOnItsOwnDay(cap: 2);
        using var metrics = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());
        var refusedPhone = AuthTestHost.NewPhone();
        await host.StartChallengeAsync(AuthTestHost.NewPhone());
        await host.StartChallengeAsync(AuthTestHost.NewPhone());

        var refused = await host.RequestChallengeAsync(refusedPhone);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Equal("dependency_unavailable", await AuthTestHost.ErrorCodeOf(refused));
        Assert.Equal(OtpDailyCap.RetryAfterSeconds, AuthTestHost.RetryAfterSecondsOf(refused));
        Assert.Equal(0, await ChallengesOfAsync(refusedPhone));
        Assert.Equal((2, 2), await CountOfAsync(host));
        Assert.Equal(1, metrics.Sum(OtpMetrics.RefusedTotal, (OtpMetrics.ReasonTag, OtpMetrics.DailyCap),
            (OtpMetrics.ChannelTag, "whatsapp")));
        // Not the gateway's failure: its accepted share stays whole (D-3).
        Assert.Equal(2, metrics.Sum(OtpMetrics.SendsTotal));
    }

    [Fact]
    public async Task A_resend_past_the_cap_leaves_the_code_already_sent_working()
    {
        await using var host = HostOnItsOwnDay(cap: 1);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var code = host.LatestCodeFor(phone);
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var resend = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resend.StatusCode);
        Assert.Equal(OtpDailyCap.RetryAfterSeconds, AuthTestHost.RetryAfterSecondsOf(resend));
        Assert.Equal(HttpStatusCode.OK, (await host.VerifyAsync(challengeId, code)).StatusCode);
    }

    [Fact]
    public async Task A_step_up_past_the_cap_is_refused_too()
    {
        // Design §4: account deletion, data export and the staff authenticator wait for the cap as sign-in does. On
        // the real day, as a token isn't valid on another: the sign-in alone brings today's count to the second cap.
        await using var host = new AuthTestHost(database);
        await using var capped = HostWith(cap: 1, host.Clock);
        var phone = AuthTestHost.NewPhone();
        var accessToken = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));

        var stepUp = await capped.SendSignedInAsync(HttpMethod.Post, "/v1/auth/otp/challenges", accessToken,
            new { phone, purpose = "STEP_UP", stepUpPurpose = "DATA_EXPORT" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, stepUp.StatusCode);
        Assert.Equal(OtpDailyCap.RetryAfterSeconds, AuthTestHost.RetryAfterSecondsOf(stepUp));
    }

    [Fact]
    public async Task Two_at_once_with_one_code_left_send_one()
    {
        // CS-48: a transaction of ours holds the day's row, so both requests pass every other check and wait for it.
        await using var host = HostOnItsOwnDay(cap: 2);
        await host.StartChallengeAsync(AuthTestHost.NewPhone());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var held = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(
            "SELECT 1 FROM identity.otp_daily_sends WHERE day = (@now AT TIME ZONE 'Asia/Kolkata')::date FOR UPDATE",
            new { now = host.Clock.UtcNow }, held);
        var requests = new[]
        {
            host.RequestChallengeAsync(AuthTestHost.NewPhone()), host.RequestChallengeAsync(AuthTestHost.NewPhone())
        };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, connection.ProcessID, waiting: 2));
        await held.RollbackAsync();

        var answers = await Task.WhenAll(requests);

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.ServiceUnavailable],
            answers.Select(answer => answer.StatusCode).Order());
        Assert.Equal((2, 2), await CountOfAsync(host));
    }

    [Fact]
    public async Task The_count_starts_again_at_midnight_in_India()
    {
        await using var host = HostOnItsOwnDay(cap: 1);
        // 18:29 UTC is 23:59 in India; a minute later it is the next day there, and still the same day in UTC.
        var today = host.Clock.UtcNow;
        host.Clock.Advance(new DateTimeOffset(today.Year, today.Month, today.Day, 18, 29, 0, TimeSpan.Zero) - today);
        await host.StartChallengeAsync(AuthTestHost.NewPhone());
        var before = await host.RequestChallengeAsync(AuthTestHost.NewPhone());
        host.Clock.Advance(TimeSpan.FromMinutes(1));

        var after = await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, before.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, after.StatusCode);
    }

    [Fact]
    public async Task The_gauge_reads_the_share_used_against_the_cap_the_api_counted_with()
    {
        var clock = new TestClock();
        clock.Advance(NextDays());
        await using var first = HostWith(cap: 4, clock);
        var none = await ReadGaugeAsync(clock.UtcNow);
        await first.StartChallengeAsync(AuthTestHost.NewPhone());
        var quarter = await ReadGaugeAsync(clock.UtcNow);
        // Raised on the API alone, as the runbook says: the worker has no copy to change.
        await using var raised = HostWith(cap: 20, clock);
        await raised.StartChallengeAsync(AuthTestHost.NewPhone());
        var afterRaise = await ReadGaugeAsync(clock.UtcNow);

        Assert.Equal((0, 0), (none["whatsapp"], none["sms"]));
        Assert.Equal((0.25, 0), (quarter["whatsapp"], quarter["sms"]));
        Assert.Equal(0.1, afterRaise["whatsapp"], precision: 6);
    }

    private AuthTestHost HostOnItsOwnDay(int cap)
    {
        var clock = new TestClock();
        clock.Advance(NextDays());
        return HostWith(cap, clock);
    }

    private AuthTestHost HostWith(int cap, TestClock clock) => new(database, new TestHostOverrides(Clock: clock),
        new Dictionary<string, string?> { ["Identity:Otp:SendsPerDay"] = cap.ToString() });

    /// <summary>Days no other test counts on: two for each, as one test runs over midnight.</summary>
    private static TimeSpan NextDays() => TimeSpan.FromDays(400 + 2 * Interlocked.Increment(ref _nextDay));

    private async Task<Dictionary<string, double>> ReadGaugeAsync(DateTimeOffset now)
    {
        var gauge = new OtpDailyCapGauge();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var readings = await gauge.ReadAsync(connection, transaction, now, CancellationToken.None);
        Assert.Equal("otp-daily-cap", gauge.Name);
        Assert.All(readings, reading => Assert.Equal(Assert.Single(gauge.Gauges).Name, reading.Name));
        return readings.ToDictionary(reading => (string)Assert.Single(reading.Tags).Value!, reading => reading.Value);
    }

    private async Task<(int Sends, int Cap)> CountOfAsync(AuthTestHost host)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, int)>("""
            SELECT sends, daily_cap FROM identity.otp_daily_sends
            WHERE day = (@now AT TIME ZONE 'Asia/Kolkata')::date AND channel = 'WHATSAPP'
            """, new { now = host.Clock.UtcNow });
    }

    private async Task<int> ChallengesOfAsync(string phone)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
    }
}
