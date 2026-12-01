using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The browser origins allowed to call the API with credentials ("Web:AllowedOrigins"): the CORS allowlist and the
/// CSRF check for cookie-authenticated requests (05 §2 web hardening, DEC-009).
/// </summary>
public sealed class WebClientOptions
{
    public const string Section = "Web";

    public string[] AllowedOrigins { get; set; } = [];

    public static WebClientOptions From(IConfiguration configuration)
    {
        var options = new WebClientOptions();
        configuration.GetSection(Section).Bind(options);
        return options;
    }

    /// <summary>True only for an exact allowed origin, e.g. "https://itsnearby.app" (scheme, host and port).</summary>
    public bool IsAllowed(string? origin) =>
        origin is not null && AllowedOrigins.Contains(origin, StringComparer.Ordinal);

    /// <summary>
    /// Each origin is scheme + host (+ port) with no path. Outside Development only https: the refresh cookie is
    /// Secure, and a plain-http origin would mean credentials over an unencrypted page.
    /// </summary>
    public void EnsureValid(IHostEnvironment environment)
    {
        foreach (var origin in AllowedOrigins)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")
                || uri.GetLeftPart(UriPartial.Authority) != origin)
                throw new InvalidOperationException(
                    $"{Section}:AllowedOrigins entry '{origin}' must be an origin such as https://itsnearby.app.");
            if (uri.Scheme == "http" && !environment.IsDevelopment())
                throw new InvalidOperationException(
                    $"{Section}:AllowedOrigins entry '{origin}' must use https outside Development.");
        }
    }
}
