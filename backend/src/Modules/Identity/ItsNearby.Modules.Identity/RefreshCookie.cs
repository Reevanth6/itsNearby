using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// DEC-009 (01 §1.3 tokens, 05 §2): a web client's refresh token lives in an HttpOnly, Secure, SameSite=Lax cookie
/// that only the refresh endpoint receives, never in a response body JavaScript could read. Mobile clients keep receiving
/// it in the body and store it in secure storage.
/// </summary>
public static class RefreshCookie
{
    /// <summary>The __Secure- prefix makes browsers refuse the cookie unless it is Secure.</summary>
    public const string Name = "__Secure-refresh";

    /// <summary>
    /// Sent only to the one endpoint that reads it; logout can still expire it (Set-Cookie with this path).
    /// </summary>
    public const string Path = "/v1/auth/token/refresh";

    /// <summary>
    /// The token from the cookie, if the request carries one (an empty one is refused by RefreshAsync).
    /// </summary>
    public static string? Read(HttpContext context) =>
        context.Request.Cookies.TryGetValue(Name, out var token) ? token : null;

    /// <summary>
    /// 200 with the session. For a web client the refresh token goes into the cookie and is left out of the body.
    /// </summary>
    public static IResult Deliver(HttpContext context, SignedIn signedIn, bool isWebClient)
    {
        if (!isWebClient) return Results.Ok(signedIn);
        // SessionService always issues a refresh token; only this method removes it from the body.
        context.Response.Cookies.Append(Name, signedIn.RefreshToken!,
            CookieOptionsExpiringAt(signedIn.RefreshExpiresAt));
        return Results.Ok(signedIn with { RefreshToken = null });
    }

    /// <summary>
    /// Logout, or a refresh the cookie can no longer pass: the browser drops the cookie (same name, path and flags,
    /// already expired), so it stops sending a dead token on every page load.
    /// </summary>
    public static void Clear(HttpContext context) =>
        context.Response.Cookies.Delete(Name, CookieOptionsExpiringAt(DateTimeOffset.UnixEpoch));

    /// <summary>
    /// CSRF check for a cookie-authenticated refresh: the request must come from an allowed web origin. SameSite=Lax
    /// already keeps the cookie off cross-site POSTs; this also stops other same-site hosts.
    /// </summary>
    public static bool IsFromAllowedOrigin(HttpContext context, WebClientOptions web) =>
        web.IsAllowed(context.Request.Headers.Origin.ToString());

    private static CookieOptions CookieOptionsExpiringAt(DateTimeOffset expires) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = Path, Expires = expires, IsEssential = true
    };
}
