using System.Text;

namespace ItsNearby.SharedKernel;

/// <summary>
/// A phone typed for the duplicate check (PROV-01.1) or a staff look-up (API-90.15), as the E.164 form branch contacts
/// and accounts store: +91 and ten digits.
/// Spellings of one number normalise to one value (security review ST-050 S-3; lesson: try a limit with other
/// spellings): any digit script, full-width forms, spaces, dashes, a leading 0 or 91.
/// </summary>
public static class IndianPhone
{
    /// <summary>The E.164 form, or null when the text isn't an Indian phone number.</summary>
    public static string? ToE164(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var digits = new string(ContactText.AsciiDigits(text.Normalize(NormalizationForm.FormKC))
            .Where(char.IsAsciiDigit).ToArray());
        var national = digits.Length switch
        {
            12 when digits.StartsWith("91", StringComparison.Ordinal) => digits[2..],
            11 when digits.StartsWith('0') => digits[1..],
            10 => digits,
            _ => null
        };
        return national is null || national.StartsWith('0') ? null : "+91" + national;
    }
}
