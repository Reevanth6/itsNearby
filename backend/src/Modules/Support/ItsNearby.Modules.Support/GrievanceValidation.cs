using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>A grievance that passed validation, its contacts normalised.</summary>
internal sealed record ValidGrievance(
    string Category, string? TargetType, Guid? TargetId, string Description, string? Email, string? PhoneE164);

/// <summary>
/// Checks a grievance (ST-080 design §3). Every message is fixed: none repeats what was sent, so a description or a
/// contact never reaches a response or a log through an error (security S-7).
/// </summary>
internal static partial class GrievanceValidation
{
    public const int MinDescriptionLength = 20;
    public const int MaxDescriptionLength = 2000;
    public const int MaxEmailLength = 254;

    public static readonly Error CategoryInvalid = Invalid("category must be one of the listed categories.");
    public static readonly Error TargetInvalid =
        Invalid("targetType and targetId come together: a listed type and a UUID.");
    public static readonly Error DescriptionInvalid =
        Invalid($"description must be {MinDescriptionLength}–{MaxDescriptionLength} characters.");
    public static readonly Error EmailInvalid = Invalid("contactEmail is not an email address.");
    public static readonly Error PhoneInvalid = Invalid("contactPhone must be an Indian mobile number.");
    public static readonly Error ContactRequired = Invalid("Give an email or a phone number so we can reply.");

    public static Result<ValidGrievance> Check(GrievanceRequest request, bool isSignedIn)
    {
        if (request.Category is null || !GrievanceValues.Categories.Contains(request.Category))
            return Result<ValidGrievance>.Fail(CategoryInvalid);
        if (!TryTarget(request.TargetType, request.TargetId, out var targetId))
            return Result<ValidGrievance>.Fail(TargetInvalid);
        var description = request.Description?.Trim() ?? "";
        if (description.Length is < MinDescriptionLength or > MaxDescriptionLength)
            return Result<ValidGrievance>.Fail(DescriptionInvalid);
        var email = Blank(request.ContactEmail) ? null : NormaliseEmail(request.ContactEmail);
        if (!Blank(request.ContactEmail) && email is null) return Result<ValidGrievance>.Fail(EmailInvalid);
        var phone = Blank(request.ContactPhone) ? null : NormalisePhone(request.ContactPhone);
        if (!Blank(request.ContactPhone) && phone is null) return Result<ValidGrievance>.Fail(PhoneInvalid);
        // A signed-in caller's account is a contact (design §3); a guest must give one.
        if (!isSignedIn && email is null && phone is null) return Result<ValidGrievance>.Fail(ContactRequired);
        return Result<ValidGrievance>.Ok(new ValidGrievance(
            request.Category, request.TargetType, targetId, description, email, phone));
    }

    /// <summary>Lower-case and trimmed, or null when it isn't an address.</summary>
    public static string? NormaliseEmail(string? typed)
    {
        var email = typed?.Trim().ToLowerInvariant();
        return email is { Length: <= MaxEmailLength } && EmailPattern().IsMatch(email) ? email : null;
    }

    /// <summary>E.164 for an Indian mobile number written as +91…, 91… or 10 digits; otherwise null.</summary>
    public static string? NormalisePhone(string? typed)
    {
        var digits = SeparatorPattern().Replace(typed?.Trim() ?? "", "");
        var e164 = digits.Length switch
        {
            10 => "+91" + digits,
            12 when digits.StartsWith("91", StringComparison.Ordinal) => "+" + digits,
            _ => digits
        };
        return IndianMobilePattern().IsMatch(e164) ? e164 : null;
    }

    private static bool TryTarget(string? targetType, string? targetId, out Guid? parsedId)
    {
        parsedId = null;
        if (Blank(targetType) && Blank(targetId)) return true;
        if (targetType is null || !GrievanceValues.TargetTypes.Contains(targetType)) return false;
        if (!Guid.TryParse(targetId, out var id)) return false;
        parsedId = id;
        return true;
    }

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);

    private static Error Invalid(string message) => new(ErrorCodes.ValidationFailed, message, 400);

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+\z")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"[\s\-()]")]
    private static partial Regex SeparatorPattern();

    // Identity's rule (PhoneNumbers.IsIndianMobile), copied: Identity keeps it internal.
    [GeneratedRegex(@"^\+91[6-9][0-9]{9}\z")]
    private static partial Regex IndianMobilePattern();
}
