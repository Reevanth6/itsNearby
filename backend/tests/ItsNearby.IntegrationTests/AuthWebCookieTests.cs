using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-013 (DEC-009, 01 §1.3 tokens, 05 §2 web hardening): a web client's refresh token lives in an HttpOnly, Secure,
/// SameSite=Lax cookie scoped to /v1/auth/token/refresh, refreshable only from an allowed web origin; CORS allows
/// that origin with credentials. Cookies are read and sent by hand: the in-memory server is http, where a Secure
/// cookie isn't sent.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthWebCookieTests(PostgresFixture database)
{
    private const string WebOrigin = "https://itsnearby.test";
    private const string CookieName = "__Secure-refresh";

    private static readonly Dictionary<string, string?> Settings = new() { ["Web:AllowedOrigins:0"] = WebOrigin };

    [Fact]
    public async Task A_web_sign_in_puts_the_refresh_token_in_a_locked_down_cookie_not_the_body()
    {
        await using var host = new AuthTestHost(database, settings: Settings);

        var (response, body) = await SignInAsync(host, clientType: "WEB");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("refreshToken").ValueKind);
        var cookie = SetCookieOf(response);
        Assert.StartsWith($"{CookieName}=", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/v1/auth/token/refresh", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrEmpty(CookieValueOf(cookie)));
    }

    [Fact]
    public async Task A_mobile_sign_in_still_gets_the_refresh_token_in_the_body_and_no_cookie()
    {
        await using var host = new AuthTestHost(database, settings: Settings);

        var (response, body) = await SignInAsync(host, clientType: "ANDROID");

        Assert.False(string.IsNullOrEmpty(body.GetProperty("refreshToken").GetString()));
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task The_web_origin_refreshes_with_the_cookie_which_rotates_and_cannot_be_replayed()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (signIn, _) = await SignInAsync(host, clientType: "WEB");
        var firstToken = CookieValueOf(SetCookieOf(signIn));

        var refreshed = await RefreshWithCookieAsync(host, firstToken, WebOrigin);
        var secondToken = CookieValueOf(SetCookieOf(refreshed));
        var replay = await RefreshWithCookieAsync(host, firstToken, WebOrigin);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Equal(JsonValueKind.Null,
            (await AuthTestHost.ReadJsonAsync(refreshed)).GetProperty("refreshToken").ValueKind);
        Assert.NotEqual(firstToken, secondToken);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode); // reuse revokes the family (DB-01.2)
        AssertExpiresTheCookie(SetCookieOf(replay));
    }

    [Fact]
    public async Task A_refused_origin_does_not_clear_the_cookie()
    {
        // A same-site page must not be able to sign the user out by provoking a refusal.
        await using var host = new AuthTestHost(database, settings: Settings);
        var (signIn, _) = await SignInAsync(host, clientType: "WEB");

        var refused = await RefreshWithCookieAsync(host, CookieValueOf(SetCookieOf(signIn)), "https://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.False(refused.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_token_in_the_body_wins_over_a_cookie()
    {
        // A mobile client that also holds a stale cookie: no origin check, token in the body, no cookie touched.
        await using var host = new AuthTestHost(database, settings: Settings);
        var (_, body) = await SignInAsync(host, clientType: "ANDROID");
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/token/refresh")
        {
            Content = JsonContent.Create(new { refreshToken = body.GetProperty("refreshToken").GetString() })
        };
        request.Headers.Add("Cookie", $"{CookieName}=stale-cookie-token");

        var response = await host.CreateClientWithoutCookieHandling().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(string.IsNullOrEmpty(
            (await AuthTestHost.ReadJsonAsync(response)).GetProperty("refreshToken").GetString()));
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example")]
    [InlineData("https://itsnearby.test.evil.example")]
    public async Task The_cookie_cannot_refresh_from_another_origin(string? origin)
    {
        // CSRF: SameSite=Lax keeps the cookie off cross-site POSTs; the origin check also stops other same-site hosts.
        await using var host = new AuthTestHost(database, settings: Settings);
        var (signIn, _) = await SignInAsync(host, clientType: "WEB");
        var token = CookieValueOf(SetCookieOf(signIn));

        var refused = await RefreshWithCookieAsync(host, token, origin);
        var allowed = await RefreshWithCookieAsync(host, token, WebOrigin);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("forbidden", await AuthTestHost.ErrorCodeOf(refused));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode); // the refused request did not spend the token
    }

    [Fact]
    public async Task An_empty_cookie_counts_as_no_session()
    {
        await using var host = new AuthTestHost(database, settings: Settings);

        var response = await RefreshWithCookieAsync(host, "", WebOrigin);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_expires_the_refresh_cookie()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (_, body) = await SignInAsync(host, clientType: "WEB");
        var client = host.CreateClientWithoutCookieHandling();
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/logout");
        request.Headers.Authorization = new("Bearer", AuthTestHost.AccessTokenOf(body));

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertExpiresTheCookie(SetCookieOf(response));
    }

    [Fact]
    public async Task Cors_allows_the_web_origin_with_credentials_and_no_other()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var client = host.CreateClientWithoutCookieHandling();

        var allowed = await client.SendAsync(Preflight("/v1/auth/token/refresh", WebOrigin));
        var other = await client.SendAsync(Preflight("/v1/auth/token/refresh", "https://evil.example"));

        Assert.Equal(WebOrigin, allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", allowed.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        // A browser caches a preflight per origin and URL: one preflight per distinct URL every 2 h.
        Assert.Equal("7200", allowed.Headers.GetValues("Access-Control-Max-Age").Single());
        Assert.False(other.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_lets_the_web_page_read_retry_after()
    {
        // The sign-in page shows a countdown from Retry-After (02 SCR-MC-18, err.OTP_RATE_LIMITED).
        await using var host = new AuthTestHost(database, settings: Settings);
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", WebOrigin);

        var response = await host.CreateClientWithoutCookieHandling().SendAsync(request);

        Assert.Contains("Retry-After", response.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }

    [Fact]
    public async Task Cors_allows_every_header_the_web_client_sends_and_nothing_else()
    {
        // API-01.3. A missing header only ever shows as an opaque CORS failure in a browser, so pin the list.
        // Accept-Language is CORS-safelisted, so browsers never ask for it in a preflight.
        await using var host = new AuthTestHost(database, settings: Settings);
        var client = host.CreateClientWithoutCookieHandling();
        const string webHeaders =
            "authorization, if-match, idempotency-key, x-step-up-token, x-device-id, x-correlation-id, content-type";

        var allowed = await client.SendAsync(Preflight("/v1/me", WebOrigin, "PATCH", webHeaders));
        var unlisted = await client.SendAsync(Preflight("/v1/me", WebOrigin, "PATCH", "x-not-in-the-list"));

        // ASP.NET answers with the allowed list and the browser enforces it, so compare the list itself.
        var allowedHeaders = AllowedHeadersOf(allowed);
        Assert.All(webHeaders.Split(", "), header => Assert.Contains(header, allowedHeaders));
        Assert.DoesNotContain("x-not-in-the-list", AllowedHeadersOf(unlisted));
    }

    private static string[] AllowedHeadersOf(HttpResponseMessage preflight) =>
        string.Join(",", preflight.Headers.GetValues("Access-Control-Allow-Headers"))
            .Split(',', StringSplitOptions.TrimEntries).Select(header => header.ToLowerInvariant()).ToArray();

    /// <summary>
    /// A browser deletes the cookie only if the expiring Set-Cookie has the same name, path and Secure.
    /// </summary>
    private static void AssertExpiresTheCookie(string setCookie)
    {
        Assert.StartsWith($"{CookieName}=;", setCookie);
        Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/v1/auth/token/refresh", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    private static HttpRequestMessage Preflight(string path, string origin, string method = "POST",
        string headers = "content-type")
    {
        var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", headers);
        return request;
    }

    private static async Task<(HttpResponseMessage Response, JsonElement Body)> SignInAsync(AuthTestHost host,
        string clientType)
    {
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var response = await host.CreateClientWithoutCookieHandling().PostAsJsonAsync("/v1/auth/otp/verify",
            new { challengeId, code = host.LatestCodeFor(phone), deviceId = "browser-1", clientType });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (response, await AuthTestHost.ReadJsonAsync(response));
    }

    private static Task<HttpResponseMessage> RefreshWithCookieAsync(AuthTestHost host, string token, string? origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/token/refresh")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Add("Cookie", $"{CookieName}={token}");
        if (origin is not null) request.Headers.Add("Origin", origin);
        return host.CreateClientWithoutCookieHandling().SendAsync(request);
    }

    private static string SetCookieOf(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie")
            .Single(cookie => cookie.StartsWith(CookieName, StringComparison.Ordinal));

    private static string CookieValueOf(string setCookie) => setCookie.Split(';')[0][(CookieName.Length + 1)..];
}
