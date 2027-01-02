using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Who runs the service ("Legal:Operator"; BUG-098, LEG-01): what the footer, the legal pages and the apps publish.
/// The values here are placeholders. The company's own go in the deploy settings, never in the public repository
/// (DEC-079).
/// </summary>
public sealed class OperatorOptions
{
    public const string Section = "Legal:Operator";

    public string LegalName { get; set; } = "Company name to be added";
    public string RegisteredOffice { get; set; } = "Address to be added";

    /// <summary>The company's identification number (CIN).</summary>
    public string CompanyNumber { get; set; } = "To be added";
    public string CustomerCareEmail { get; set; } = "care@itsnearby.example";
    public string CustomerCarePhone { get; set; } = "To be added";

    internal IEnumerable<(string Setting, string Value)> Published() =>
    [
        ($"{Section}:{nameof(LegalName)}", LegalName),
        ($"{Section}:{nameof(RegisteredOffice)}", RegisteredOffice),
        ($"{Section}:{nameof(CompanyNumber)}", CompanyNumber),
        ($"{Section}:{nameof(CustomerCareEmail)}", CustomerCareEmail),
        ($"{Section}:{nameof(CustomerCarePhone)}", CustomerCarePhone)
    ];
}

/// <summary>
/// BUG-098: every detail we publish about ourselves is given, and is no placeholder outside Development. People and
/// the law rely on these, so the API doesn't start rather than show "to be added" to the public.
/// </summary>
internal static class PublishedDetails
{
    /// <summary>Lets a test host run with the placeholders. Production refuses them whatever this says.</summary>
    public const string AllowPlaceholdersSetting = "Legal:AllowPlaceholders";

    private static readonly string[] PlaceholderWords = ["to be added", "to be appointed"];

    /// <summary>Domains that nobody can own (RFC 2606). Only as an ending: a real address may hold the letters.</summary>
    private static readonly string[] PlaceholderEndings = [".example", ".invalid"];

    public static void EnsurePublishable(GrievanceOptions grievances, OperatorOptions company,
        IConfiguration configuration, IHostEnvironment environment)
    {
        var details = company.Published().Concat(grievances.Published()).ToList();
        if (details.FirstOrDefault(detail => string.IsNullOrWhiteSpace(detail.Value)) is { Setting: { } missing })
            throw new InvalidOperationException($"{missing} is required.");
        if (environment.IsDevelopment()) return;
        if (!environment.IsProduction() && configuration.GetValue(AllowPlaceholdersSetting, false)) return;
        var placeholders = details.Where(detail => IsPlaceholder(detail.Value)).Select(detail => detail.Setting)
            .ToList();
        if (placeholders.Count > 0)
            throw new InvalidOperationException(
                $"Still a placeholder in {environment.EnvironmentName}: {string.Join(", ", placeholders)} (BUG-098).");
    }

    private static bool IsPlaceholder(string value) =>
        PlaceholderWords.Any(word => value.Contains(word, StringComparison.OrdinalIgnoreCase))
        || PlaceholderEndings.Any(ending => value.TrimEnd().EndsWith(ending, StringComparison.OrdinalIgnoreCase));
}
