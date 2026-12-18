using System.Diagnostics.Metrics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>
/// <c>PrivacyCanary:*</c> (ST-082 design §7, §11; LEG-03, T-11). Off unless <c>Marker</c> is set. The marker is the
/// text seeded into the canary branch's private address; it and the request key come from the secret store, one per
/// environment, and are never in the repo, a rule or a log. <see cref="Probe"/> is what the worker's job needs to read
/// the public routes; the API needs only the marker (log and trace watch) and the request key (to keep the canary's
/// searches out of search data).
/// </summary>
public sealed partial record PrivacyCanaryOptions(string Marker, string RequestKey, CanaryProbeOptions? Probe)
{
    public const string Section = "PrivacyCanary";

    /// <summary>Requests carrying this header with the request key are the canary's own (design §11).</summary>
    public const string RequestKeyHeader = "X-Canary-Key";

    /// <summary>
    /// Reads and checks the section; null when it is not configured. Throws at start-up when unusable.
    /// </summary>
    public static PrivacyCanaryOptions? From(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);
        var marker = NullIfBlank(section["Marker"]);
        var requestKey = NullIfBlank(section["RequestKey"]);
        var baseUrl = NullIfBlank(section["BaseUrl"]);
        if (marker is null && requestKey is null && baseUrl is null) return null;
        if (marker is null || !MarkerPattern().IsMatch(marker))
            throw Invalid("Marker", "must be 24 to 128 letters, digits or hyphens");
        // Security review S-20: the watch reads text before the patterns run, but a marker they would mask (ten
        // digits in a row) is refused too, so a step that redacts without the watch still leaves it whole.
        if (LogRedactor.Redact(marker) != marker)
            throw Invalid("Marker", "must be left as it is by the log redaction (no phone-like run of digits)");
        if (requestKey is null) throw Invalid("RequestKey", "is required with the marker");
        SecretRules.EnsureStrong($"{Section}:RequestKey", requestKey);
        return new PrivacyCanaryOptions(marker, requestKey,
            baseUrl is null ? null : CanaryProbeOptions.From(section, baseUrl, marker));
    }

    internal static InvalidOperationException Invalid(string key, string rule) =>
        new($"{Section}:{key} {rule} (ST-082 privacy canary).");

    internal static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Letters, digits and hyphens only, so the marker reads the same in JSON, a URL and a log line.
    [GeneratedRegex("^[A-Za-z0-9-]{24,128}$")]
    private static partial Regex MarkerPattern();
}

/// <summary>
/// What the worker's job reads (design §11): the public base URL (as a user reaches it, through Cloudflare), the seeded
/// SERVICE_AREA_ONLY branch, its private point, the text that finds it in search and suggestions, and, for the
/// signed-in profile, the seeded account's first refresh token.
/// </summary>
public sealed record CanaryProbeOptions(Uri BaseUrl, Guid BranchId, double PrivateLatitude, double PrivateLongitude,
    string SearchText, int SearchOffsetMeters, int RequestTimeoutSeconds, string? AccountRefreshToken)
{
    /// <summary>T-11: a coordinate this close to the private point is a leak.</summary>
    public const double HitRadiusMeters = 200;

    public const int DefaultSearchOffsetMeters = 1000;
    public const int DefaultRequestTimeoutSeconds = 10;
    private const int MaxSearchOffsetMeters = 5000;
    private const int MaxRequestTimeoutSeconds = 30;

    internal static CanaryProbeOptions From(IConfigurationSection section, string baseUrl, string marker)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            throw PrivacyCanaryOptions.Invalid("BaseUrl", "must be an absolute http or https URL");
        if (!Guid.TryParse(section["BranchId"], out var branchId))
            throw PrivacyCanaryOptions.Invalid("BranchId", "must be the seeded branch's id");
        var latitude = NumberOf(section, "PrivateLatitude", -90, 90);
        var longitude = NumberOf(section, "PrivateLongitude", -180, 180);
        var searchText = PrivacyCanaryOptions.NullIfBlank(section["SearchText"])
            ?? throw PrivacyCanaryOptions.Invalid("SearchText", "is required: the text that finds the branch");
        // Security review S-26: the search text is sent in every canary request's query, so it never holds the marker.
        if (searchText.Contains(marker, StringComparison.OrdinalIgnoreCase))
            throw PrivacyCanaryOptions.Invalid("SearchText", "must not hold the marker");
        // The search starts this far from the private point: an origin inside the hit radius would be echoed back
        // in the response's location and read as a leak.
        var offset = WholeNumberOf(section, "SearchOffsetMeters", DefaultSearchOffsetMeters,
            (int)(2 * HitRadiusMeters), MaxSearchOffsetMeters);
        var timeout = WholeNumberOf(section, "RequestTimeoutSeconds", DefaultRequestTimeoutSeconds, 1,
            MaxRequestTimeoutSeconds);
        return new CanaryProbeOptions(url, branchId, latitude, longitude, searchText, offset, timeout,
            PrivacyCanaryOptions.NullIfBlank(section["AccountRefreshToken"]));
    }

    private static double NumberOf(IConfigurationSection section, string key, double minimum, double maximum)
    {
        if (!double.TryParse(section[key], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || double.IsNaN(value) || value < minimum || value > maximum)
            throw PrivacyCanaryOptions.Invalid(key, $"must be a number from {minimum} to {maximum}");
        return value;
    }

    private static int WholeNumberOf(IConfigurationSection section, string key, int fallback, int minimum,
        int maximum)
    {
        if (PrivacyCanaryOptions.NullIfBlank(section[key]) is not { } text) return fallback;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            || value < minimum || value > maximum)
            throw PrivacyCanaryOptions.Invalid(key, $"must be a whole number from {minimum} to {maximum}");
        return value;
    }
}

/// <summary>
/// The canary's counters (design §11): <c>privacy_canary_hits_total{surface}</c> (any increase pages, P1),
/// <c>privacy_canary_runs_total{outcome}</c> (no clean or hit run in 30 min is P2) and
/// <c>privacy_canary_errors_total{surface}</c> (a refusal, a 5xx, a timeout, an answer that isn't JSON or one without
/// what the check reads). Labels are the fixed surfaces and outcomes below. Each host counts its own log and trace
/// surfaces; the worker's job the rest.
/// </summary>
public sealed class PrivacyCanaryMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.PrivacyCanary";
    public const string HitsTotal = "privacy_canary_hits_total";
    public const string RunsTotal = "privacy_canary_runs_total";
    public const string ErrorsTotal = "privacy_canary_errors_total";
    public const string SurfaceTag = "surface";
    public const string OutcomeTag = "outcome";

    private readonly Counter<long> _hits;
    private readonly Counter<long> _runs;
    private readonly Counter<long> _errors;

    public PrivacyCanaryMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(MeterName);
        _hits = meter.CreateCounter<long>(HitsTotal, "{hit}",
            "The privacy canary's marker or private point seen, by surface (LEG-03, T-11).");
        _runs = meter.CreateCounter<long>(RunsTotal, "{run}", "Privacy canary runs, by outcome.");
        _errors = meter.CreateCounter<long>(ErrorsTotal, "{check}",
            "Privacy canary checks that got no usable answer, by surface.");
    }

    public void RecordZeros()
    {
        foreach (var surface in CanarySurfaces.All)
        {
            _hits.Add(0, MetricTags.Of(SurfaceTag, surface));
            _errors.Add(0, MetricTags.Of(SurfaceTag, surface));
        }
        foreach (var outcome in CanaryRunOutcomes.All) _runs.Add(0, MetricTags.Of(OutcomeTag, outcome));
    }

    public void RecordHit(string surface) => _hits.Add(1, MetricTags.Of(SurfaceTag, surface));

    public void RecordError(string surface) => _errors.Add(1, MetricTags.Of(SurfaceTag, surface));

    public void RecordRun(string outcome) => _runs.Add(1, MetricTags.Of(OutcomeTag, outcome));
}

/// <summary>Where the canary looks (design §11).</summary>
public static class CanarySurfaces
{
    public const string Profile = "profile";
    public const string SignedInProfile = "profile_signed_in";
    public const string Search = "search";
    public const string Suggestions = "suggestions";

    /// <summary>A log record leaving the API or the worker (the Loki side, done before export).</summary>
    public const string Log = "log";

    /// <summary>A span leaving the API or the worker (the Tempo side, before export; security review S-21).</summary>
    public const string Trace = "trace";

    public static readonly IReadOnlyList<string> All = [Profile, SignedInProfile, Search, Suggestions, Log, Trace];
}

/// <summary>How a canary run ended.</summary>
public static class CanaryRunOutcomes
{
    /// <summary>Every surface answered and none held the marker or the point.</summary>
    public const string Clean = "clean";

    /// <summary>At least one surface leaked.</summary>
    public const string Hit = "hit";

    /// <summary>No leak seen, but a surface gave no usable answer: not a proof of "no leak".</summary>
    public const string Error = "error";

    public static readonly IReadOnlyList<string> All = [Clean, Hit, Error];
}

/// <summary>
/// Recognises the canary's own requests by <see cref="PrivacyCanaryOptions.RequestKeyHeader"/> (design §11), so they
/// stay out of search history, zero-result counts, searched names and interpretation samples. Compared as SHA-256
/// digests in fixed time. Registered only when the canary is configured.
/// </summary>
public sealed class CanaryRequests(PrivacyCanaryOptions options)
{
    private readonly byte[] _keyDigest = SHA256.HashData(Encoding.UTF8.GetBytes(options.RequestKey));

    public bool Carries(string? headerValue) => headerValue is not null
        && CryptographicOperations.FixedTimeEquals(_keyDigest, SHA256.HashData(Encoding.UTF8.GetBytes(headerValue)));

    /// <summary>Whether this request is the canary's; false wherever the canary isn't configured.</summary>
    public static bool IsCanary(HttpContext context) =>
        context.RequestServices.GetService<CanaryRequests>() is { } canary
        && canary.Carries(context.Request.Headers[PrivacyCanaryOptions.RequestKeyHeader].FirstOrDefault());
}

/// <summary>
/// The log and trace side of the canary (design §11, security review S-8, S-20, S-21): every text a log record or a
/// span takes out of the process is searched for the marker just before the redaction's patterns run, so a marker
/// they would mask (an email's name, a phone-like run) is still seen; a find counts
/// <c>privacy_canary_hits_total</c> on the <c>log</c> or <c>trace</c> surface. A value dropped, rounded or hashed by
/// its field's name never leaves and is not searched. Each text that holds the marker (a value, a template, a
/// message) counts once per output: a record written to both outputs (console and OTLP) counts for each. The marker
/// is held only here and in the worker's job, never in a Loki rule, so no rule or dashboard can disclose it.
/// </summary>
public sealed class CanaryLogWatch(PrivacyCanaryOptions options, PrivacyCanaryMetrics metrics)
{
    public void Inspect(string text, string surface)
    {
        if (text.Contains(options.Marker, StringComparison.OrdinalIgnoreCase)) metrics.RecordHit(surface);
    }
}
