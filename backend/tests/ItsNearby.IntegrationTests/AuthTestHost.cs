using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Modules.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ItsNearby.IntegrationTests;

/// <summary>Drives the sign-in API for a test: one API host, a fixed clock and the dev OTP inbox (ST-010).</summary>
internal sealed class AuthTestHost : IAsyncDisposable
{
    private readonly DatabaseApiFactory _factory;

    public AuthTestHost(PostgresFixture database, TestHostOverrides? overrides = null,
        IDictionary<string, string?>? settings = null)
    {
        Clock = overrides?.Clock ?? new TestClock();
        var overridesWithClock = (overrides ?? new TestHostOverrides()) with { Clock = Clock };
        _factory = new DatabaseApiFactory(database.ConnectionString, settings, overridesWithClock);
        Client = _factory.CreateClient();
    }

    public TestClock Clock { get; }

    public HttpClient Client { get; }

    /// <summary>A client that leaves Set-Cookie headers alone, so a test can read and send cookies itself.</summary>
    public HttpClient CreateClientWithoutCookieHandling() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false
        });

    public IServiceProvider Services => _factory.Services;

    private static int _nextPhone;

    /// <summary>
    /// A phone no other test in this run uses, so per-phone limits never collide. From the fake range of
    /// CS §6 (+91 99999 xxxxx), widened to 5 digits: a full run signs in more than 1,000 users since ST-060, and a
    /// number handed out twice gave a "new" user the first one's consents. Each run starts with an empty database (one
    /// container per run), so the counter restarting is fine.
    /// </summary>
    public static string NewPhone() => $"+9199999{Interlocked.Increment(ref _nextPhone) % 100_000:D5}";

    public Task<HttpResponseMessage> RequestChallengeAsync(string phone, string? deviceId = null,
        string? channel = null) =>
        SendAsync(HttpMethod.Post, "/v1/auth/otp/challenges",
            new { phone, purpose = "LOGIN", channel, locale = "en" }, deviceId);

    public async Task<Guid> StartChallengeAsync(string phone)
    {
        var response = await RequestChallengeAsync(phone);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("challengeId").GetGuid();
    }

    public string LatestCodeFor(string phone) => Services.GetRequiredService<DevOtpInbox>().Snapshot()[phone];

    public Task<HttpResponseMessage> VerifyAsync(Guid challengeId, string code, string clientType = "ANDROID") =>
        SendAsync(HttpMethod.Post, "/v1/auth/otp/verify", new { challengeId, code, deviceId = "device-1", clientType });

    public Task<HttpResponseMessage> ResendAsync(Guid challengeId, string? acceptLanguage = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/auth/otp/challenges/{challengeId}/resend");
        if (acceptLanguage is not null) request.Headers.AcceptLanguage.ParseAdd(acceptLanguage);
        return Client.SendAsync(request);
    }

    /// <summary>Requests a code and verifies it; returns the sign-in response body.</summary>
    public async Task<JsonElement> SignInAsync(string phone)
    {
        var challengeId = await StartChallengeAsync(phone);
        var response = await VerifyAsync(challengeId, LatestCodeFor(phone));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    /// <summary>
    /// Signs in and grants the three consents the gate needs (DEC-006), for tests of gated endpoints; the version is
    /// appsettings.json Identity:Privacy.
    /// </summary>
    public async Task<JsonElement> SignInWithConsentsAsync(string phone)
    {
        var signedIn = await SignInAsync(phone);
        var consents = new[] { "TERMS", "PRIVACY", "AGE_18_PLUS" }
            .Select(type => new { type, granted = true, policyVersion = "draft-2026-11" });
        var response = await SendSignedInAsync(HttpMethod.Put, "/v1/me/consents", AccessTokenOf(signedIn),
            new { consents });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return signedIn;
    }

    public Task<HttpResponseMessage> RefreshAsync(string? refreshToken) =>
        SendAsync(HttpMethod.Post, "/v1/auth/token/refresh", new { refreshToken });

    public Task<HttpResponseMessage> LogoutAsync(string? accessToken, object? body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/logout");
        if (accessToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null) request.Content = JsonContent.Create(body);
        return Client.SendAsync(request);
    }

    /// <summary>A request with the caller's access token, a JSON body and extra headers when given.</summary>
    public Task<HttpResponseMessage> SendSignedInAsync(HttpMethod method, string path, string? accessToken,
        object? body = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (accessToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null) request.Content = JsonContent.Create(body);
        // Without validation, so a test can send a header the API must refuse (an unquoted If-Match).
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            Assert.True(request.Headers.TryAddWithoutValidation(name, value), name);
        return Client.SendAsync(request);
    }

    /// <summary>
    /// API-10.6: confirms with a STEP_UP code sent to the account phone; returns the X-Step-Up-Token.
    /// </summary>
    public async Task<string> GrantStepUpAsync(string phone, string accessToken, string purpose)
    {
        var challenge = await SendSignedInAsync(HttpMethod.Post, "/v1/auth/otp/challenges", accessToken,
            new { phone, purpose = "STEP_UP", stepUpPurpose = purpose });
        Assert.Equal(HttpStatusCode.Accepted, challenge.StatusCode);
        var challengeId = (await ReadJsonAsync(challenge)).GetProperty("challengeId").GetGuid();
        var grant = await SendSignedInAsync(HttpMethod.Post, "/v1/auth/step-up", accessToken,
            new { challengeId, code = LatestCodeFor(phone), purpose });
        Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        return (await ReadJsonAsync(grant)).GetProperty("stepUpToken").GetString()!;
    }

    public static string AccessTokenOf(JsonElement signedIn) => signedIn.GetProperty("accessToken").GetString()!;

    public static string RefreshTokenOf(JsonElement signedIn) => signedIn.GetProperty("refreshToken").GetString()!;

    /// <summary>The caller as the bearer handler builds it: authenticated, with the user and session claims.</summary>
    public static ClaimsPrincipal PrincipalOf(JsonElement signedIn)
    {
        var token = new JsonWebToken(AccessTokenOf(signedIn));
        return new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(IdentityClaims.UserId, token.Subject),
            new Claim(IdentityClaims.SessionId, token.GetClaim(IdentityClaims.SessionId).Value)
        ], authenticationType: "Bearer"));
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    public static async Task<string?> ErrorCodeOf(HttpResponseMessage response) =>
        (await ReadJsonAsync(response)).GetProperty("code").GetString();

    public static int RetryAfterSecondsOf(HttpResponseMessage response) =>
        int.Parse(response.Headers.GetValues("Retry-After").Single());

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body, string? deviceId = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        if (deviceId is not null) request.Headers.Add("X-Device-Id", deviceId);
        return Client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
    }
}

/// <summary>Records codes like the fake, and can be switched to reject messages mid-test.</summary>
internal sealed class SwitchableOtpSender : IOtpSender
{
    public bool IsRejecting { get; set; }

    public Dictionary<string, string> LatestCodes { get; } = new();

    public Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel,
        CancellationToken ct)
    {
        if (IsRejecting) return Task.FromResult(new SendResult("rejected", Accepted: false));
        LatestCodes[phoneE164] = code;
        return Task.FromResult(new SendResult($"switchable-{Guid.CreateVersion7()}", Accepted: true));
    }
}

/// <summary>Remembers the locale of the last message it was asked to send.</summary>
internal sealed class RecordingLocaleOtpSender : IOtpSender
{
    public string? LastLocale { get; private set; }

    public Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel,
        CancellationToken ct)
    {
        LastLocale = locale;
        return Task.FromResult(new SendResult("recorded", Accepted: true));
    }
}

/// <summary>An OTP provider that never answers; only the caller's cancellation ends the call.</summary>
internal sealed class HangingOtpSender : IOtpSender
{
    public async Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel,
        CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return new SendResult("never", Accepted: true);
    }
}

/// <summary>An OTP provider that is down: rejects the message or throws (ARC-06 adapter failure).</summary>
internal sealed class FailingOtpSender(Exception? exceptionToThrow = null) : IOtpSender
{
    public Task<SendResult> SendAsync(string phoneE164, string code, string locale, OtpChannel channel,
        CancellationToken ct) =>
        exceptionToThrow is null
            ? Task.FromResult(new SendResult("rejected", Accepted: false))
            : Task.FromException<SendResult>(exceptionToThrow);
}
