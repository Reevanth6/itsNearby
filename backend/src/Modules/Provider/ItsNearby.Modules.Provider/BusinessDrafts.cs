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
/// (ST-053 design §17.2); <see cref="NameKn"/> names it on the Kannada dashboard (ST-053 UX review U23).
/// </summary>
public sealed record MyBusinessDto(
    Guid Id,
    string Name,
    string? NameKn,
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

    /// <summary>
    /// The fields to store, or the first problem found, naming its field in <c>errors[]</c>. A website that stays
    /// <paramref name="keptWebsite"/> isn't checked again: one from before a rule would stop every other edit, and
    /// customers see none that breaks a rule, as its approval checks it (ST-121 design §4). Nor is a category of
    /// <paramref name="keptCategories"/>, which may have been hidden since (BUG-103); customers don't see that one.
    /// </summary>
    public static Result<BusinessFields> Check(BusinessFields fields, SearchVocabulary vocabulary,
        string? keptWebsite = null, IReadOnlyList<Guid>? keptCategories = null)
    {
        var problem = NameProblem(fields) ?? TextProblem(fields)
            ?? CategoryProblem(fields, vocabulary, keptCategories ?? [])
            ?? (Blank(fields.Website) == keptWebsite ? null : WebsiteProblem(fields.Website));
        if (problem is not null) return Result<BusinessFields>.Fail(problem);

        var categoryIds = fields.CategoryIds.Append(fields.PrimaryCategoryId).Distinct().ToList();
        return Result<BusinessFields>.Ok(fields with
        {
            DisplayName = fields.DisplayName.Trim(),
            DisplayNameKn = Blank(fields.DisplayNameKn),
            LegalName = Blank(fields.LegalName),
            Description = Blank(fields.Description),
            Website = Blank(fields.Website),
            CategoryIds = categoryIds
        });
    }

    /// <summary>
    /// The same rules for the three fields a claimant may prepare (ST-119 design §4.3), so that what is kept can be
    /// saved later.
    /// </summary>
    public static Result<ListingWords> CheckWords(ListingWords words)
    {
        var fields = new BusinessFields(words.DisplayName, null, null, Guid.Empty, [], words.Description,
            words.Website);
        return (NameProblem(fields) ?? TextProblem(fields) ?? WebsiteProblem(fields.Website)) is { } problem
            ? Result<ListingWords>.Fail(problem)
            : Result<ListingWords>.Ok(new ListingWords(words.DisplayName.Trim(), Blank(words.Description),
                Blank(words.Website)));
    }

    private static Error? NameProblem(BusinessFields fields)
    {
        var length = fields.DisplayName.Trim().Length;
        if (length < 2)
            return Invalid("displayName", ProviderFieldCodes.TooShort, "displayName must be at least 2 characters.");
        if (length > MaximumNameLength)
            return Invalid("displayName", ProviderFieldCodes.TooLong,
                $"displayName must be at most {MaximumNameLength} characters.");
        (string Field, string? Text)[] names =
        [
            ("displayName", fields.DisplayName), ("displayNameKn", fields.DisplayNameKn),
            ("legalName", fields.LegalName)
        ];
        return names.FirstOrDefault(name => !BranchFieldRules.IsOneVisibleLine(name.Text)) is { Field: { } field }
            ? Invalid(field, ProviderFieldCodes.Invalid, "Names must be on one line, without hidden characters.")
            : null;
    }

    private static Error? TextProblem(BusinessFields fields)
    {
        (string Field, string? Text, int Maximum)[] limits =
        [
            ("displayNameKn", fields.DisplayNameKn, MaximumNameLength),
            ("legalName", fields.LegalName, MaximumLegalNameLength),
            ("description", fields.Description, MaximumDescriptionLength)
        ];
        var tooLong = limits.FirstOrDefault(limit => limit.Text?.Trim().Length > limit.Maximum);
        if (tooLong.Field is { } longField)
            return Invalid(longField, ProviderFieldCodes.TooLong,
                $"{longField} must be at most {tooLong.Maximum} characters.");
        if (fields.Description is { } description && !VisibleText.IsAllowed(description, allowsLineBreaks: true))
            return Invalid("description", ProviderFieldCodes.Invalid, "description must hold no hidden characters.");

        (string Field, string? Text)[] publicTexts =
        [
            ("displayName", fields.DisplayName), ("displayNameKn", fields.DisplayNameKn),
            ("legalName", fields.LegalName), ("description", fields.Description)
        ];
        return publicTexts.FirstOrDefault(text => ContactText.HasContactDetails(text.Text)) is { Field: { } field }
            ? ProviderErrors.ContactDetails(field)
            : null;
    }

    private static Error? CategoryProblem(BusinessFields fields, SearchVocabulary vocabulary,
        IReadOnlyList<Guid> keptCategories)
    {
        var visible = vocabulary.Categories.Select(category => category.Id).ToHashSet();
        var all = fields.CategoryIds.Append(fields.PrimaryCategoryId).Distinct().ToList();
        if (all.Count > MaximumCategories)
            return Invalid("categoryIds", ProviderFieldCodes.TooLong,
                $"A business has at most {MaximumCategories} categories.");
        return all.Except(keptCategories).All(visible.Contains)
            ? null
            : Invalid("categoryIds", ProviderFieldCodes.Invalid,
                "Every category must be one of the published categories.");
    }

    private static Error? WebsiteProblem(string? website) =>
        Blank(website) is { } link ? WebsiteLink.ProblemOf(link) : null;

    private static Error Invalid(string field, string code, string message) =>
        ProviderErrors.FieldValidation(field, code, message);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
