using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>API-40.3 request: a new business, created as a DRAFT the caller may edit until it is verified.</summary>
public sealed record CreateBusinessRequest(
    string? DisplayName,
    string? DisplayNameKn,
    string? LegalName,
    Guid? PrimaryCategoryId,
    IReadOnlyList<Guid>? CategoryIds,
    string? Description,
    string? Website,
    bool AcknowledgeDuplicates);

/// <summary>
/// API-40.4 PATCH: only the fields given change, and an empty string clears an optional one. The If-Match header
/// carries the version read.
/// </summary>
public sealed record UpdateBusinessRequest(
    string? DisplayName,
    string? DisplayNameKn,
    string? LegalName,
    Guid? PrimaryCategoryId,
    IReadOnlyList<Guid>? CategoryIds,
    string? Description,
    string? Website);

/// <summary>A draft business as its creator sees it (API-40.3/40.4).</summary>
public sealed record BusinessDto(
    Guid Id,
    string DisplayName,
    string? DisplayNameKn,
    string? LegalName,
    Guid PrimaryCategoryId,
    IReadOnlyList<Guid> CategoryIds,
    string? Description,
    string? Website,
    string VerificationStatus,
    string PublicationStatus,
    string ManagementStatus,
    int Version);

/// <summary>
/// API-40.1: a business the caller works on: one where they hold an ACTIVE role, or an open draft they created
/// (<c>DRAFT_CREATOR</c>). <see cref="OperationalStatus"/> lets the dashboard's switcher mark a closed business
/// (ST-053 design §17.2).
/// </summary>
public sealed record MyBusinessDto(
    Guid Id,
    string Name,
    IReadOnlyList<string> Roles,
    string VerificationStatus,
    string PublicationStatus,
    string ManagementStatus,
    string OperationalStatus,
    int BranchCount);

/// <summary>The checked values of a create or a full update, ready to store.</summary>
public sealed record BusinessFields(
    string DisplayName,
    string? DisplayNameKn,
    string? LegalName,
    Guid PrimaryCategoryId,
    IReadOnlyList<Guid> CategoryIds,
    string? Description,
    string? Website);

/// <summary>Checks a business's fields against API-40.3 and DEC-032.</summary>
public static class BusinessFieldRules
{
    public const int MaximumCategories = 10;
    public const int MaximumNameLength = 120;
    public const int MaximumLegalNameLength = 200;
    public const int MaximumDescriptionLength = 2000;

    /// <summary>The fields to store, or the first problem found.</summary>
    public static Result<BusinessFields> Check(BusinessFields fields, SearchVocabulary vocabulary)
    {
        var displayName = fields.DisplayName.Trim();
        if (displayName.Length is < 2 or > MaximumNameLength)
            return Fail($"displayName must be 2 to {MaximumNameLength} characters.");
        if (TextProblem(fields) is { } problem) return Result<BusinessFields>.Fail(problem);
        if (CategoryProblem(fields, vocabulary) is { } categories) return Fail(categories);
        if (WebsiteProblem(fields.Website) is { } website) return Result<BusinessFields>.Fail(website);

        var categoryIds = fields.CategoryIds.Append(fields.PrimaryCategoryId).Distinct().ToList();
        return Result<BusinessFields>.Ok(fields with
        {
            DisplayName = displayName,
            DisplayNameKn = Blank(fields.DisplayNameKn),
            LegalName = Blank(fields.LegalName),
            Description = Blank(fields.Description),
            Website = Blank(fields.Website),
            CategoryIds = categoryIds
        });
    }

    private static Error? TextProblem(BusinessFields fields)
    {
        // Names are one line: a line break would let text hide past what a reviewer reads (developer lessons).
        if (HasLineBreak(fields.DisplayName) || HasLineBreak(fields.DisplayNameKn) || HasLineBreak(fields.LegalName))
            return ProviderErrors.Validation("Names must be on one line.");
        if (fields.DisplayNameKn?.Trim().Length > MaximumNameLength)
            return ProviderErrors.Validation($"displayNameKn must be at most {MaximumNameLength} characters.");
        if (fields.LegalName?.Trim().Length > MaximumLegalNameLength)
            return ProviderErrors.Validation($"legalName must be at most {MaximumLegalNameLength} characters.");
        if (fields.Description?.Trim().Length > MaximumDescriptionLength)
            return ProviderErrors.Validation($"description must be at most {MaximumDescriptionLength} characters.");

        (string Field, string? Text)[] publicTexts =
        [
            ("displayName", fields.DisplayName), ("displayNameKn", fields.DisplayNameKn),
            ("legalName", fields.LegalName), ("description", fields.Description)
        ];
        return publicTexts.FirstOrDefault(text => ContactText.HasContactDetails(text.Text)) is { Field: { } field }
            ? ProviderErrors.ContactDetails(field)
            : null;
    }

    private static string? CategoryProblem(BusinessFields fields, SearchVocabulary vocabulary)
    {
        var visible = vocabulary.Categories.Select(category => category.Id).ToHashSet();
        var all = fields.CategoryIds.Append(fields.PrimaryCategoryId).Distinct().ToList();
        if (all.Count > MaximumCategories) return $"A business has at most {MaximumCategories} categories.";
        return all.All(visible.Contains) ? null : "Every category must be one of the published categories.";
    }

    private static Error? WebsiteProblem(string? website)
    {
        if (Blank(website) is not { } text) return null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || text.Any(char.IsWhiteSpace))
            return ProviderErrors.Validation("website must be an https:// address.");
        return ContactText.IsMessagingLink(uri) ? ProviderErrors.ContactDetails("website") : null;
    }

    private static bool HasLineBreak(string? text) => text is not null && text.Any(char.IsControl);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Result<BusinessFields> Fail(string message) =>
        Result<BusinessFields>.Fail(ProviderErrors.Validation(message));
}
