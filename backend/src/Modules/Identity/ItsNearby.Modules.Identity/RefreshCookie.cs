using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// DEC-009 (01 §1.3 tokens, 05 §2): a web client's refresh token lives in an HttpOnly, Secure, SameSite=Lax cookie
/// that only the auth endpoints receive, never in a response body JavaScript could read. Mobile clients keep receiving
/// it in the body and store it in secure storage.
/// </summary>
public static class RefreshCookie
{
    /// <summary>The __Secure- prefix makes browsers refuse the cookie unless it is Secure.</summary>
    public const string Name = "__Secure-refresh";

    /// <summary>Sent only to the auth endpoints that need it (refresh, logout), never to every API call.</summary>
    public const string Path = "/v1/auth";

    public const string WebClientType = "WEB";

    /// <summary>The token from the cookie, if the request carries one (an empty one is refused by RefreshAsync).</summary>
    public static string? Read(HttpContext context) =>
        context.Request.Cookies.TryGetValue(Name, out var token) ? token : null;

    /// <summary>
    /// 200 with the session. For a web client the refresh token goes into the cookie and is left out of the body.
    /// </summary>
    public static IResult Deliver(HttpContext context, SignedIn signedIn, bool isWebClient)
    {
        if (!isWebClient) return Results.Ok(signedIn);
        // SessionService always issues a refresh token; only this method removes it from the body.
        context.Response.Cookies.Append(Name, signedIn.RefreshToken!, Options(signedIn.RefreshExpiresAt));
        return Results.Ok(signedIn with { RefreshToken = null });
    }

    /// <summary>Logout: the browser drops the cookie (same name, path and flags, already expired).</summary>
    public static void Clear(HttpContext context) =>
        context.Response.Cookies.Append(Name, "", Options(DateTimeOffset.UnixEpoch));

    /// <summary>
    /// CSRF check for a cookie-authenticated refresh: the request must come from an allowed web origin. SameSite=Lax
    /// already keeps the cookie off cross-site POSTs; this also stops other same-site hosts.
    /// </summary>
    public static bool IsFromAllowedOrigin(HttpContext context, WebClientOptions web) =>
        web.IsAllowed(context.Request.Headers.Origin.ToString());

    private static CookieOptions Options(DateTimeOffset expires) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = Path, Expires = expires, IsEssential = true
    };
}
