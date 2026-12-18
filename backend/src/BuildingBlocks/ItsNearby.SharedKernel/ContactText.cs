using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ItsNearby.SharedKernel;

/// <summary>
/// DEC-032 (security review ST-050 S-4, ST-040 S-3; here for the audit log too, ST-090): a business's public text
/// may not hold a phone number or an email, which a guest would otherwise see before signing in (ADR-12). The
/// text is normalised first, so other spellings of the same number count: full-width and compatibility forms
/// (NFKC), digits of any script, and separators between digits, invisible ones too
/// ("98450 12345", "98450_12345", "೯೮೪೫೦೧೨೩೪೫", "９８４５０１２３４５").
/// </summary>
public static partial class ContactText
{
    private static readonly string[] MessagingHosts =
        ["wa.me", "api.whatsapp.com", "whatsapp.com", "chat.whatsapp.com"];

    /// <summary>True when the text holds something shaped like a phone number or an email address.</summary>
    public static bool HasContactDetails(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var normalised = Normalised(text);
        return DigitRunRegex().IsMatch(SeparatorsBetweenDigitsRegex().Replace(normalised, ""))
               || EmailRegex().IsMatch(normalised) || SpelledEmailRegex().IsMatch(normalised);
    }

    /// <summary>
    /// The text with each phone- or email-shaped run replaced by <c>[phone]</c> or <c>[email]</c>, after the same
    /// normalisation (security review ST-090 S-1: an audit note keeps its meaning without the contact detail).
    /// </summary>
    public static string Mask(string text)
    {
        var normalised = Normalised(text);
        var withoutEmails = SpelledEmailRegex().Replace(EmailRegex().Replace(normalised, EmailToken), EmailToken);
        // Only a run that holds ten digits is replaced, with the separators HasContactDetails ignores, so whatever it
        // calls a phone number is masked. A date alone keeps its eight digits and stays; a date followed by a time
        // can reach ten and is masked with it, which errs on the safe side.
        return SpacedDigitRunRegex().Replace(withoutEmails,
            run => run.Value.Count(char.IsAsciiDigit) >= PhoneDigits ? PhoneToken : run.Value);
    }

    /// <summary>True for a link to a messaging chat, which is a phone number by another name.</summary>
    public static bool IsMessagingLink(Uri website) =>
        MessagingHosts.Any(host => website.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                                   || website.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));

    private static string Normalised(string text) => AsciiDigits(text.Normalize(NormalizationForm.FormKC));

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

    // What joins the digits on either side (security code review ST-060 C-1): a run of spaces, dots, dashes, slashes,
    // brackets, underscores, stars or invisible format characters (the zero-width space and joiners); or one comma or
    // colon straight between two digits ("98450,12345", "98450:12345"). A comma or colon with a space after it ends
    // the run, so lists and times stay text: "1,500, 2,000, 3,500", "10:00-13:00, 16:00-20:00" (architect review of
    // the slice).
    private const string Separator = @"(?:[\s.\-/()\[\]_*\p{Cf}]+|[,:])";

    [GeneratedRegex(@"(?<=\d)" + Separator + @"(?=\d)")]
    private static partial Regex SeparatorsBetweenDigitsRegex();

    /// <summary>What <see cref="Mask"/> puts in place of a phone number.</summary>
    public const string PhoneToken = "[phone]";

    /// <summary>What <see cref="Mask"/> puts in place of an email address.</summary>
    public const string EmailToken = "[email]";

    private const int PhoneDigits = 10;

    // Digits joined by the separators of SeparatorsBetweenDigitsRegex.
    [GeneratedRegex(@"\d(?:" + Separator + @"?\d)*")]
    private static partial Regex SpacedDigitRunRegex();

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
