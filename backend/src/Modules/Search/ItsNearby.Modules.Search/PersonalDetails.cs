using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Search;

/// <summary>
/// What in the words of a search names or reaches a person (05 §4, data minimisation): one rule for the two logs that
/// keep such words, the zero-result count (<see cref="ZeroResultLog"/>) and the interpretation sample
/// (<see cref="QueryInterpretationLog"/>). Security review ST-032-ST-033 S-2 and S-3.
/// </summary>
internal static partial class PersonalDetails
{
    private const string MaskedNumber = "#";

    /// <summary>An email address, or a UPI ID ("ramesh@okaxis"), which has no dot and pays a person.</summary>
    public static bool HasAddress(string text) => Address().IsMatch(text);

    /// <summary>A phone number or another long number.</summary>
    public static bool HasLongNumber(string text) => LongNumber().IsMatch(text);

    /// <summary>The text with "#" for each long number.</summary>
    public static string WithoutLongNumbers(string text) => LongNumber().Replace(text, MaskedNumber);

    /// <summary>
    /// 7 or more digits, in any script, however they are spaced: "98450 12345", "080-2345-6789", "(080) 2345 6789".
    /// </summary>
    [GeneratedRegex(@"\d(?:[\s\-./()]*\d){6,}", RegexOptions.CultureInvariant)]
    private static partial Regex LongNumber();

    /// <summary>Text, "@", text; the full-width and the small "@" too, which normalising turns into it.</summary>
    [GeneratedRegex(@"[^\s@\uFF20\uFE6B][@\uFF20\uFE6B][^\s@\uFF20\uFE6B]", RegexOptions.CultureInvariant)]
    private static partial Regex Address();
}
