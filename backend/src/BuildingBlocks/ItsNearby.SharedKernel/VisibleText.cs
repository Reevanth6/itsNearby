using System.Globalization;
using System.Text;

namespace ItsNearby.SharedKernel;

/// <summary>
/// Which characters a text shown to others may hold (security reviews ST-011-ST-012 S-3, ST-053 S-76 and S-83;
/// DEC-062): none that changes how the text reads without showing itself. Refused: control characters (a line feed
/// or carriage return only where line breaks are allowed), line and paragraph separators (U+2028, U+2029), every
/// format character, such as a right-to-left override (U+202E), an Arabic letter mark (U+061C), a zero-width space
/// (U+200B), a soft hyphen (U+00AD) or a tag character (U+E0001), and the blank-looking characters of
/// <see cref="InvisibleOrBlank"/>. Checked per Unicode scalar (Rune), so a character outside the BMP can't slip through
/// as a surrogate pair. The zero-width non-joiner and joiner (U+200C, U+200D) stay allowed: Kannada spelling needs
/// them (D013).
/// </summary>
public static class VisibleText
{
    public const int ZeroWidthNonJoiner = 0x200C;
    public const int ZeroWidthJoiner = 0x200D;
    private const int LineFeed = 0x0A;
    private const int CarriageReturn = 0x0D;

    /// <summary>
    /// Unicode Default_Ignorable_Code_Point characters outside the Format category, plus blank-looking characters.
    /// Renderers draw them as nothing (even unassigned ones), so they can hide data after a letter, or make a name
    /// look empty (Trim() doesn't remove them). U+FE0E/U+FE0F stay allowed for emoji presentation.
    /// </summary>
    private static readonly (int First, int Last)[] InvisibleOrBlank =
    [
        (0x034F, 0x034F), // combining grapheme joiner
        (0x115F, 0x1160), // Hangul choseong and jungseong fillers
        (0x17B4, 0x17B5), // Khmer inherent vowels
        (0x180B, 0x180F), // Mongolian free variation selectors
        (0x2065, 0x2065), // reserved, default ignorable
        (0x2800, 0x2800), // braille pattern blank
        (0x3164, 0x3164), // Hangul filler
        (0xFE00, 0xFE0D), // variation selectors 1–14
        (0xFFA0, 0xFFA0), // halfwidth Hangul filler
        (0xFFF0, 0xFFF8), // reserved, default ignorable
        (0x16FE4, 0x16FE4), // Khitan filler
        (0xE0000, 0xE0FFF) // plane 14: tags, variation selectors supplement, reserved
    ];

    /// <summary>
    /// Whether this character may be shown; a line break only when <paramref name="allowsLineBreaks"/>. A line feed
    /// and a carriage return are each allowed alone: a lone CR reads as a line break, as in old Mac text.
    /// </summary>
    public static bool IsAllowed(Rune rune, bool allowsLineBreaks = false) => Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.Control => allowsLineBreaks && rune.Value is LineFeed or CarriageReturn,
        UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => false,
        UnicodeCategory.Format => rune.Value is ZeroWidthNonJoiner or ZeroWidthJoiner,
        _ => !InvisibleOrBlank.Any(range => rune.Value >= range.First && rune.Value <= range.Last)
    };

    /// <summary>
    /// Whether every character of the text may be shown. A lone surrogate reads as U+FFFD here; the JSON reader
    /// refuses it before (security code review ST-060 C-6).
    /// </summary>
    public static bool IsAllowed(string text, bool allowsLineBreaks = false)
    {
        foreach (var rune in text.EnumerateRunes())
            if (!IsAllowed(rune, allowsLineBreaks)) return false;
        return true;
    }

    /// <summary>
    /// The text without the two joiners, for a check that reads words across them (a link): they are allowed, so
    /// "shop" U+200D ".com" must still read as a domain (security review ST-053 S-83).
    /// </summary>
    public static string WithoutJoiners(string text) =>
        text.Replace(NonJoinerText, "", StringComparison.Ordinal).Replace(JoinerText, "", StringComparison.Ordinal);

    private const string NonJoinerText = "\u200C";
    private const string JoinerText = "\u200D";
}
