using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>
/// <c>Telemetry:*</c> (ST-082 design §2, §11; DEC-049). With no <c>OtlpEndpoint</c> nothing is exported, so tests and a
/// bare <c>dotnet run</c> are unchanged; the API refuses to start in Production without it (as fake adapters are
/// refused, ARC-06.3). The endpoint's auth header and the user id key come from the secret store.
/// </summary>
public sealed record TelemetryOptions(Uri? OtlpEndpoint, string? OtlpHeaders, double TraceSampleRatio,
    byte[] UserIdHashKey)
{
    public const string Section = "Telemetry";

    /// <summary>
    /// Design §11: every trace outside production, a fifth in production (Grafana free tier, DEC-049 Q5).
    /// </summary>
    public const double DefaultRatio = 1.0;

    public const double DefaultProductionRatio = 0.2;

    /// <summary>Reads and checks the section; throws at start-up, never on first use, when it is unusable.</summary>
    public static TelemetryOptions From(IConfiguration configuration, IHostEnvironment environment,
        bool isEndpointRequiredInProduction)
    {
        var section = configuration.GetSection(Section);
        var endpoint = EndpointOf(section["OtlpEndpoint"]);
        var headers = NullIfBlank(section["OtlpHeaders"]);
        if (environment.IsProduction() && isEndpointRequiredInProduction && (endpoint is null || headers is null))
            throw new InvalidOperationException(
                "Telemetry:OtlpEndpoint and Telemetry:OtlpHeaders are required in Production (ST-082, ARC-09.1).");
        return new TelemetryOptions(endpoint, headers, RatioOf(section["TraceSampleRatio"], environment),
            UserIdHashKeyOf(section["UserIdHashKey"], environment));
    }

    private static Uri? EndpointOf(string? value)
    {
        if (NullIfBlank(value) is not { } text) return null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Telemetry:OtlpEndpoint must be an absolute http or https URL.");
        // Each signal's path is added to it (v1/traces, v1/logs, v1/metrics), so it must end in a slash.
        return endpoint.AbsoluteUri.EndsWith('/') ? endpoint : new Uri(endpoint.AbsoluteUri + "/");
    }

    private static double RatioOf(string? value, IHostEnvironment environment)
    {
        if (NullIfBlank(value) is not { } text)
            return environment.IsProduction() ? DefaultProductionRatio : DefaultRatio;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio)
            || ratio is < 0 or > 1 || double.IsNaN(ratio))
            throw new InvalidOperationException("Telemetry:TraceSampleRatio must be a number from 0 to 1.");
        return ratio;
    }

    /// <summary>
    /// Required in Production (DEC-049 Q6) and checked as every secret is. Elsewhere, when absent, each process takes a
    /// random key: its hashes still join one process's records, and join nothing across restarts.
    /// </summary>
    private static byte[] UserIdHashKeyOf(string? value, IHostEnvironment environment)
    {
        if (NullIfBlank(value) is { } key)
        {
            SecretRules.EnsureStrong("Telemetry:UserIdHashKey", key);
            SecretRules.EnsureNotLocalDevelopment(environment, key);
            return Encoding.UTF8.GetBytes(key);
        }
        if (environment.IsProduction())
            throw new InvalidOperationException("Telemetry:UserIdHashKey is required in Production (DEC-049).");
        return RandomNumberGenerator.GetBytes(SecretRules.MinimumBytes);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
