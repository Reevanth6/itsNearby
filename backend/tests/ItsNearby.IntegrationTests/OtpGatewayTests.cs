using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Modules.Identity;
using ItsNearby.UnitTests;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-094: the one channel codes go out on (design §3), the circuit breaker in front of the provider (§6, ARC-06.1)
/// and the per-IP limit on an IPv6 network (D-1).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OtpGatewayTests(PostgresFixture database) : IDisposable
{
    private static readonly TimeSpan OpenFor = TimeSpan.FromSeconds(30);

    private static readonly Dictionary<string, string?> OpensAfterTwo = new()
    {
        ["Identity:Otp:FailuresToOpenCircuit"] = "2"
    };

    private readonly MetricCapture _calls = MetricCapture.ForStaticMeter(ExternalCallMetrics.MeterName);

    public void Dispose() => _calls.Dispose();

    [Fact]
    public async Task Codes_go_out_on_whatsapp_and_no_other_channel_is_offered()
    {
        var sender = new DownableOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));

        var unnamed = await host.RequestChallengeAsync(AuthTestHost.NewPhone());
        var named = await host.RequestChallengeAsync(AuthTestHost.NewPhone(), channel: "WHATSAPP");
        var sms = await host.RequestChallengeAsync(AuthTestHost.NewPhone(), channel: "SMS");

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.BadRequest],
            [unnamed.StatusCode, named.StatusCode, sms.StatusCode]);
        Assert.Equal([OtpChannel.WhatsApp, OtpChannel.WhatsApp], sender.Channels);
    }

    [Fact]
    public async Task A_challenge_on_a_channel_no_longer_used_is_not_resent()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE identity.otp_challenges SET channel = 'SMS' WHERE id = @challengeId",
                new { challengeId });
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var resend = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resend.StatusCode);
    }

    [Fact]
    public async Task An_open_circuit_answers_at_once_and_writes_nothing()
    {
        var sender = new DownableOtpSender { IsDown = true };
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender), OpensAfterTwo);
        await host.RequestChallengeAsync(AuthTestHost.NewPhone());
        await host.RequestChallengeAsync(AuthTestHost.NewPhone());
        using var metrics = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());
        var countBefore = await DaySendsAsync(host);
        var phone = AuthTestHost.NewPhone();

        // Three tries: neither the phone's limits nor DEC-005's pause of it (two failures) may see them.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var refused = await host.RequestChallengeAsync(phone);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
            Assert.Null(refused.Headers.RetryAfter);
        }

        Assert.Equal(2, sender.Channels.Count);
        Assert.Equal(0, await ChallengesOfAsync(phone));
        Assert.Equal(countBefore, await DaySendsAsync(host));
        Assert.Equal(3, metrics.Sum(OtpMetrics.SendsTotal, (OtpMetrics.ResultTag, OtpMetrics.Failed)));
        Assert.Equal(3, _calls.All(ExternalCallMetrics.CounterName)
            .Count(call => call.HasTags(("adapter", OtpDispatch.AdapterName),
                ("outcome", ExternalCallOutcomes.Rejected))));

        sender.IsDown = false;
        host.Clock.Advance(OpenFor);
        Assert.Equal(HttpStatusCode.Accepted, (await host.RequestChallengeAsync(phone)).StatusCode);
    }

    [Fact]
    public async Task A_resend_while_the_circuit_is_open_leaves_the_code_already_sent_working()
    {
        var sender = new DownableOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender), OpensAfterTwo);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        sender.IsDown = true;
        await host.RequestChallengeAsync(AuthTestHost.NewPhone());
        await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        var resend = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resend.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.VerifyAsync(challengeId, sender.Codes[phone])).StatusCode);
    }

    [Fact]
    public async Task One_ipv6_network_shares_the_limit_of_one_address()
    {
        // D-1: a /64 is one subscriber's, who can take a new address in it for every code.
        var limit = new Dictionary<string, string?> { ["Identity:Otp:SendsPerIpPerHour"] = "1" };
        var network = $"2001:db8:{Random.Shared.Next(1, 0xffff):x}:{Random.Shared.Next(1, 0xffff):x}";
        async Task<HttpStatusCode> AskFromAsync(string address)
        {
            await using var host = new AuthTestHost(database,
                new TestHostOverrides(ClientIpAddress: IPAddress.Parse(address)), limit);
            return (await host.RequestChallengeAsync(AuthTestHost.NewPhone())).StatusCode;
        }

        var first = await AskFromAsync($"{network}::1");
        var sameNetwork = await AskFromAsync($"{network}:aaaa::2");
        var otherNetwork = await AskFromAsync("2001:db8:0:ffff::1");

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests, HttpStatusCode.Accepted],
            [first, sameNetwork, otherNetwork]);
    }

    [Fact]
    public async Task An_ipv4_address_mapped_to_ipv6_is_the_same_address()
    {
        var limit = new Dictionary<string, string?> { ["Identity:Otp:SendsPerIpPerHour"] = "1" };
        var address = $"198.18.{Random.Shared.Next(0, 255)}.{Random.Shared.Next(1, 255)}";
        await using var plain = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse(address)), limit);
        await using var mapped = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse($"::ffff:{address}")), limit);

        var first = await plain.RequestChallengeAsync(AuthTestHost.NewPhone());
        var second = await mapped.RequestChallengeAsync(AuthTestHost.NewPhone());

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests], [first.StatusCode, second.StatusCode]);
    }

    [Fact]
    public async Task A_resend_counts_against_its_ipv6_network()
    {
        var limit = new Dictionary<string, string?> { ["Identity:Otp:SendsPerIpPerHour"] = "2" };
        var network = $"2001:db8:{Random.Shared.Next(1, 0xffff):x}:{Random.Shared.Next(1, 0xffff):x}";
        await using var first = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse($"{network}::1")), limit);
        await using var neighbour = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse($"{network}::2")), limit);
        var challengeId = await first.StartChallengeAsync(AuthTestHost.NewPhone());
        await neighbour.StartChallengeAsync(AuthTestHost.NewPhone());
        first.Clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.TooManyRequests, (await first.ResendAsync(challengeId)).StatusCode);
    }

    [Fact]
    public async Task A_send_goes_on_and_is_recorded_when_the_caller_hangs_up()
    {
        // S-4: the provider may have taken the message, and bills it.
        var sender = new SlowOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();
        using var hangUp = new CancellationTokenSource();
        var request = host.Client.PostAsJsonAsync("/v1/auth/otp/challenges", new { phone, purpose = "LOGIN" },
            hangUp.Token);
        await sender.Started.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await hangUp.CancelAsync();
        // Answered before the request is awaited: the test server ends a cancelled request only once the API has.
        sender.Answer.SetResult(new SendResult("slow-1", Accepted: true));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(30)));

        Assert.False(sender.WasCancelled);
        Assert.Equal("slow-1", await ProviderMessageOfAsync(phone));
    }

    [Theory]
    [InlineData("Identity:Otp:VerifyRequestsPerIpPerMinute", "/v1/auth/otp/verify")]
    [InlineData("RateLimiting:Guest:BurstRequests", "/v1/legal/policies")]
    public async Task The_requests_of_one_ipv6_network_share_the_in_memory_limits(string setting, string path)
    {
        // S-3: the code checks and the general guest limit, as the sends above.
        await using var host = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse("10.1.2.3")), new Dictionary<string, string?>
            {
                [setting] = "1",
                ["Network:TrustedProxies:Networks:0"] = "10.0.0.0/8"
            });
        async Task<bool> IsLimitedAsync(string address)
        {
            var isVerify = path.EndsWith("verify", StringComparison.Ordinal);
            using var request = new HttpRequestMessage(isVerify ? HttpMethod.Post : HttpMethod.Get, path);
            if (isVerify)
                request.Content = JsonContent.Create(new { challengeId = Guid.CreateVersion7(), code = "123456" });
            request.Headers.Add("X-Forwarded-For", address);
            return (await host.Client.SendAsync(request)).StatusCode == HttpStatusCode.TooManyRequests;
        }

        var first = await IsLimitedAsync("2001:db8:1:2::1");
        var sameNetwork = await IsLimitedAsync("2001:db8:1:2:ffff::2");
        var otherNetwork = await IsLimitedAsync("2001:db8:1:3::1");

        Assert.Equal((false, true, false), (first, sameNetwork, otherNetwork));
    }

    private async Task<int> ChallengesOfAsync(string phone)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
    }

    /// <summary>The recorded message id, once the request nobody waits for any more has written it.</summary>
    private async Task<string?> ProviderMessageOfAsync(string phone)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var messageId = await connection.ExecuteScalarAsync<string?>(
                "SELECT provider_message_id FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
            if (messageId is not null) return messageId;
            await Task.Delay(100);
        }
        return null;
    }

    private async Task<int> DaySendsAsync(AuthTestHost host)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("""
            SELECT coalesce(sum(sends), 0)::int FROM identity.otp_daily_sends
            WHERE day = (@now AT TIME ZONE 'Asia/Kolkata')::date
            """, new { now = host.Clock.UtcNow });
    }
}

/// <summary>Remembers each send's channel and code; fails like a provider that is down while told to.</summary>
internal sealed class DownableOtpSender : IOtpSender
{
    public bool IsDown { get; set; }

    public List<OtpChannel> Channels { get; } = [];

    public Dictionary<string, string> Codes { get; } = [];

    public Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel,
        CancellationToken ct)
    {
        Channels.Add(channel);
        if (IsDown) return Task.FromException<SendResult>(new HttpRequestException("provider down"));
        Codes[phoneE164] = code;
        return Task.FromResult(new SendResult($"downable-{Guid.CreateVersion7()}", Accepted: true));
    }
}

/// <summary>Answers when the test says so, and remembers whether its call was cancelled before.</summary>
internal sealed class SlowOtpSender : IOtpSender
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource<SendResult> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool WasCancelled { get; private set; }

    public async Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel,
        CancellationToken ct)
    {
        await using var registration = ct.Register(() => WasCancelled = true);
        Started.SetResult();
        return await Answer.Task;
    }
}
