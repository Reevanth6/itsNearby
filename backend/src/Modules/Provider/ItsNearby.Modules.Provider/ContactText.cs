using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// DEC-032 (security review ST-050 S-4, ST-040 S-3): a business's public text may not hold a phone number or an
/// email, which a guest would otherwise see before signing in (ADR-12). The text is normalised first, so other
/// spellings of the same number count: full-width and compatibility forms (NFKC), digits of any script, and spaces,
/// dots, dashes, slashes and brackets between digits ("98450 12345", "೯೮೪೫೦೧೨೩೪೫", "９８４５０１２３４５").
/// </summary>
public static partial class ContactText
{
    private static readonly string[] MessagingHosts =
        ["wa.me", "api.whatsapp.com", "whatsapp.com", "chat.whatsapp.com"];

    /// <summary>True when the text holds something shaped like a phone number or an email address.</summary>
    public static bool HasContactDetails(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var normalised = AsciiDigits(text.Normalize(NormalizationForm.FormKC));
        return DigitRunRegex().IsMatch(SeparatorsBetweenDigitsRegex().Replace(normalised, ""))
               || EmailRegex().IsMatch(normalised) || SpelledEmailRegex().IsMatch(normalised);
    }

    /// <summary>True for a link to a messaging chat, which is a phone number by another name.</summary>
    public static bool IsMessagingLink(Uri website) =>
        MessagingHosts.Any(host => website.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                                   || website.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));

    /// <summary>Every decimal digit, of any script, as its ASCII digit; other characters unchanged.</summary>
    public static string AsciiDigits(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
            builder.Append(char.IsDigit(character)
                ? (char)('0' + (int)CharUnicodeInfo.GetDecimalDigitValue(character))
                : character);
        return builder.ToString();
    }

    [GeneratedRegex(@"(?<=\d)[\s.\-/()\[\]]+(?=[\d(\[])")]
    private static partial Regex SeparatorsBetweenDigitsRegex();

    // Ten digits in a row: an Indian mobile, or a landline with its STD code.
    [GeneratedRegex(@"\d{10,}")]
    private static partial Regex DigitRunRegex();

    [GeneratedRegex(@"[^\s@]+@[^\s@]+\.[a-z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex EmailRegex();

    // "name at gmail dot com", "name (at) gmail (dot) com", "name[at]gmail[dot]com".
    [GeneratedRegex(@"\w+\s*(?:\(at\)|\[at\]|\bat\b)\s*\w+\s*(?:\(dot\)|\[dot\]|\bdot\b)\s*\w{2,}",
        RegexOptions.IgnoreCase)]
    private static partial Regex SpelledEmailRegex();
}

/// <summary>
/// A phone typed for the duplicate check (PROV-01.1), as the E.164 form branch contacts store: +91 and ten digits.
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
