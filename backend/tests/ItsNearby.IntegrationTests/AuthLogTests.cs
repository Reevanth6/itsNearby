using System.Net;
using System.Text.RegularExpressions;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-085 (05 §2 T-01, TC-S-02; ARC-09.1): a whole sign-in, read back from the host's log: no line holds a code or the
/// person's number, whatever went wrong on the way. The limits themselves are <see cref="AuthChallengeTests"/>,
/// <see cref="AuthAbuseTests"/>, <see cref="OtpLaneTests"/> and <see cref="OtpDailyCapTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthLogTests(PostgresFixture database)
{
    // Every line the product writes, however quiet, and the framework's as a careful operator might turn them up.
    private static readonly Dictionary<string, string?> Loud = new()
    {
        ["Logging:LogLevel:Default"] = "Trace", ["Logging:LogLevel:Microsoft.AspNetCore"] = "Information"
    };

    [Fact]
    public async Task No_log_line_of_a_sign_in_holds_a_code_or_the_number()
    {
        var logs = new RecordingLogger();
        var sender = new SwitchableOtpSender();
        var phone = AuthTestHost.NewPhone();
        var codes = new List<string>();
        await using (var host = Host(logs, sender))
        {
            var challengeId = await host.StartChallengeAsync(phone);
            codes.Add(sender.LatestCodes[phone]);
            var wrong = WrongCodeFor(codes[0]);
            codes.Add(wrong);
            Assert.False((await host.VerifyAsync(challengeId, wrong)).IsSuccessStatusCode);
            var signedIn = await host.VerifyAsync(challengeId, codes[0]);
            Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
            var token = AuthTestHost.AccessTokenOf(await AuthTestHost.ReadJsonAsync(signedIn));
            codes.AddRange(await StepUpAsync(host, sender, phone, token));

            sender.IsRejecting = true;
            var refused = await host.RequestChallengeAsync(phone);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        }

        AssertSaysNothingOf(logs, phone, codes);
    }

    [Fact]
    public async Task A_sender_s_error_that_quotes_the_number_and_the_code_is_logged_without_them()
    {
        // A vendor's client can put its whole request into the error it throws (ARC-06.4).
        var logs = new RecordingLogger();
        var phone = AuthTestHost.NewPhone();
        await using (var host = Host(logs, new FailingOtpSender(
                         new InvalidOperationException($"POST to={phone} code=481516 was refused"))))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.RequestChallengeAsync(phone)).StatusCode);
        }

        // Support can still find it by the number's end.
        Assert.Contains(logs.Entries, entry => entry.Message.Contains($"+91XXXXXX{phone[^4..]}"));
        AssertSaysNothingOf(logs, phone, ["481516"]);
    }

    private AuthTestHost Host(RecordingLogger logs, Adapters.IOtpSender sender) =>
        new(database, new TestHostOverrides(OtpSender: sender,
            Services: services => services.AddSingleton<ILoggerProvider>(new RecordingProvider(logs))), Loud);

    /// <summary>API-10.6 with a code sent twice (API-10.2); returns both codes.</summary>
    private static async Task<string[]> StepUpAsync(AuthTestHost host, SwitchableOtpSender sender, string phone,
        string token)
    {
        var asked = await host.SendSignedInAsync(HttpMethod.Post, "/v1/auth/otp/challenges", token,
            new { phone, purpose = "STEP_UP", stepUpPurpose = StepUpPurposes.AccountDeletion });
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        var challengeId = (await AuthTestHost.ReadJsonAsync(asked)).GetProperty("challengeId").GetGuid();
        var first = sender.LatestCodes[phone];
        host.Clock.Advance(TimeSpan.FromMinutes(1)); // past the wait before a resend
        Assert.Equal(HttpStatusCode.Accepted, (await host.ResendAsync(challengeId)).StatusCode);
        var code = sender.LatestCodes[phone];
        var granted = await host.SendSignedInAsync(HttpMethod.Post, "/v1/auth/step-up", token,
            new { challengeId, code, purpose = StepUpPurposes.AccountDeletion });
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        return [first, code];
    }

    private static string WrongCodeFor(string code) => code == "123456" ? "654321" : "123456";

    private static void AssertSaysNothingOf(RecordingLogger logs, string phone, IReadOnlyList<string> codes)
    {
        var lines = logs.Entries.Select(entry => $"{entry.Message} {entry.Exception}").ToList();
        Assert.Contains(lines, line => line.Contains("/v1/auth/otp/challenges")); // the recorder hears the requests
        Assert.DoesNotContain(lines, line => line.Contains(phone[3..], StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => codes.Any(code => HoldsTheCode(line, code)));
    }

    /// <summary>
    /// The code as a number of its own: six digits inside an id, or after a time's or a duration's point, are chance.
    /// </summary>
    private static bool HoldsTheCode(string line, string code) =>
        Regex.IsMatch(line, $@"(?<![0-9A-Za-z.\-]){code}(?![0-9A-Za-z\-])");
}
