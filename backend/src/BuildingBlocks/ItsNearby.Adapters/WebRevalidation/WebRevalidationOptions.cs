using ItsNearby.Adapters.Resilience;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Adapters.WebRevalidation;

/// <summary>
/// The web's refresh route (ST-051 design §22, security review S-8, S-10). ST-084 sets <see cref="BaseUrl"/> and the
/// secret from the secret store. Every other value is a provisional build default, set in
/// "Adapters:WebRevalidator:Http".
/// </summary>
public sealed class WebRevalidationOptions
{
    public const string Section = "Adapters:WebRevalidator:Http";
    public const string ProviderName = "Http";
    public const string HttpClientName = "web-revalidate";

    /// <summary>The adapter's name in <c>external_calls_total</c>.</summary>
    public const string AdapterName = "web-revalidate";

    /// <summary>The web's route, under <see cref="BaseUrl"/>.</summary>
    public const string RoutePath = "api/revalidate";

    /// <summary>The web's address, such as https://web.internal/; https in Production (S-10).</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>Shared with the web's <c>REVALIDATE_SECRET</c>; sent only in the Authorization header (S-8).</summary>
    public string Secret { get; set; } = "";

    /// <summary>The deadline for one attempt.</summary>
    public int TimeoutMilliseconds { get; set; } = 5000;

    /// <summary>Further attempts after a transient failure (ARC-06); then the job gives up (design §22.3).</summary>
    public int Retries { get; set; } = 2;

    /// <summary>Transient failures in a row that open the circuit.</summary>
    public int FailuresToOpen { get; set; } = 5;

    /// <summary>How long an open circuit refuses calls.</summary>
    public int OpenForSeconds { get; set; } = 60;

    public Uri RouteUri => new(new Uri(BaseUrl.EndsWith('/') ? BaseUrl : BaseUrl + "/"), RoutePath);

    public ExternalCallOptions Calls => new(TimeSpan.FromMilliseconds(TimeoutMilliseconds), Retries,
        FailuresToOpen, TimeSpan.FromSeconds(OpenForSeconds));

    /// <summary>Reads and checks the options; the secret's strength is the caller's check (SecretRules).</summary>
    public static WebRevalidationOptions From(IConfiguration configuration, bool isProduction)
    {
        var options = new WebRevalidationOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid(isProduction);
        return options;
    }

    /// <summary>Fails at startup, not at the first refresh, when a value is unusable.</summary>
    public void EnsureValid(bool isProduction)
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var baseUrl)
            || (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException($"{Section}:{nameof(BaseUrl)} must be an http(s) address.");
        // S-10: the secret never crosses a network in clear in Production.
        if (isProduction && baseUrl.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException($"{Section}:{nameof(BaseUrl)} must be https in Production.");
        if (TimeoutMilliseconds <= 0 || Retries < 0 || FailuresToOpen <= 0 || OpenForSeconds <= 0)
            throw new InvalidOperationException(
                $"{Section}: TimeoutMilliseconds, FailuresToOpen and OpenForSeconds must be positive, and Retries " +
                "can't be negative.");
    }
}
