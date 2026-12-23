using System.Diagnostics.Metrics;
using System.Net;
using Dapper;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Modules.Identity;
using ItsNearby.UnitTests;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-082 slice 2 (design §6: the OTP gateway and spend alerts): what a real challenge and code check add to
/// <c>otp_sends_total</c>, <c>otp_verifies_total</c> and <c>external_calls_total{adapter="otp"}</c>, read from the test
/// host's meters. The adapter counter's meter is process-wide; every OTP send runs in this serial collection.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OtpMetricsTests(PostgresFixture database) : IDisposable
{
    private readonly MetricCapture _calls = MetricCapture.ForStaticMeter(ExternalCallMetrics.MeterName);

    public void Dispose() => _calls.Dispose();

    [Fact]
    public async Task An_accepted_send_and_each_check_result_are_counted_by_channel()
    {
        await using var host = new AuthTestHost(database);
        using var metrics = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());
        var phone = AuthTestHost.NewPhone();
        var response = await host.RequestChallengeAsync(phone, channel: "WHATSAPP");
        var challengeId = (await AuthTestHost.ReadJsonAsync(response)).GetProperty("challengeId").GetGuid();
        var code = host.LatestCodeFor(phone);

        await host.VerifyAsync(challengeId, code == "000000" ? "111111" : "000000");
        await host.VerifyAsync(challengeId, code);
        await host.VerifyAsync(challengeId, code);
        await host.VerifyAsync(Guid.CreateVersion7(), code);

        Assert.Equal(1, metrics.Sum(OtpMetrics.SendsTotal, (OtpMetrics.ResultTag, OtpMetrics.Accepted),
            (OtpMetrics.ChannelTag, "whatsapp")));
        Assert.Equal([(IdentityErrors.OtpInvalid, "whatsapp"), (OtpMetrics.Verified, "whatsapp"),
            (IdentityErrors.OtpAlreadyUsed, "whatsapp"), (IdentityErrors.OtpInvalid, OtpMetrics.UnknownChannel)],
            metrics.All(OtpMetrics.VerifiesTotal)
                .Select(check => ((string)check.Tags["result"]!, (string)check.Tags["channel"]!)));
        Assert.Equal([ExternalCallOutcomes.Success], OtpCalls());
    }

    [Fact]
    public async Task A_check_whose_sign_in_is_rolled_back_is_not_counted()
    {
        // CS-47: a suspended user's right code is VERIFIED inside the transaction, which is then rolled back.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        await host.SignInAsync(phone);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE identity.users SET status = 'SUSPENDED' WHERE phone_e164 = @phone",
                new { phone });
        var challengeId = await host.StartChallengeAsync(phone);
        using var metrics = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());
        var verify = await host.VerifyAsync(challengeId, host.LatestCodeFor(phone));

        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
        Assert.Empty(metrics.All(OtpMetrics.VerifiesTotal));
    }

    [Theory]
    [InlineData(false, OtpMetrics.NotAccepted, ExternalCallOutcomes.Success)]
    [InlineData(true, OtpMetrics.Failed, ExternalCallOutcomes.Failure)]
    public async Task A_send_the_provider_refuses_or_fails_is_counted_as_such(bool doesProviderThrow,
        string sendResult, string callOutcome)
    {
        var sender = new FailingOtpSender(doesProviderThrow ? new HttpRequestException("provider down") : null);
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        using var metrics = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());

        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await host.RequestChallengeAsync(AuthTestHost.NewPhone())).StatusCode);

        Assert.Equal(1, metrics.Sum(OtpMetrics.SendsTotal, (OtpMetrics.ResultTag, sendResult),
            (OtpMetrics.ChannelTag, "whatsapp")));
        Assert.Equal([callOutcome], OtpCalls());
    }

    [Fact]
    public async Task A_send_that_times_out_is_a_failed_send_and_a_timed_out_call()
    {
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: new HangingOtpSender()),
            new Dictionary<string, string?> { ["Identity:Otp:SendTimeoutSeconds"] = "1" });
        using var metrics = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());

        await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        Assert.Equal(1, metrics.Sum(OtpMetrics.SendsTotal, (OtpMetrics.ResultTag, OtpMetrics.Failed)));
        Assert.Equal([ExternalCallOutcomes.Timeout], OtpCalls());
    }

    private string[] OtpCalls() => _calls.All(ExternalCallMetrics.CounterName)
        .Where(call => call.HasTags(("adapter", OtpDispatch.AdapterName)))
        .Select(call => (string)call.Tags["outcome"]!).ToArray();
}
