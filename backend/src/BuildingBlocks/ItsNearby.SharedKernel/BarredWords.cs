using System.Globalization;
using System.Text;

namespace ItsNearby.SharedKernel;

/// <summary>
/// Words that stand for what the product never lists (08 §3.26: liquor, tobacco, weapons, explosives, gambling, adult
/// services), in English and Kannada. One list for every screen (ST-083 design §3, BUG-100), matched by whole words, so
/// that "Barber" isn't "bar". A first list: the lawyer's (pack 2, L-41) replaces it. The starter listings' rules have a
/// version that goes up with each change here; a test holds the two together.
/// </summary>
public static class BarredWords
{
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "wine", "wines", "winery", "wineries", "liquor", "liquors", "distillery", "distilleries",
        "brewery", "breweries", "brewing", "microbrewery", "brewhouse", "brewhouses", "brewpub", "brewpubs",
        "gastropub", "gastropubs", "bar", "bars", "pub", "pubs", "tavern", "taproom", "beer", "beers", "biergarten",
        "spirits", "arrack", "toddy",
        "tobacco", "cigar", "cigars", "cigarette", "cigarettes", "beedi", "beedis", "hookah", "shisha", "sheesha",
        "vape", "vapes", "gutka",
        "gun", "guns", "arms", "ammunition", "firearm", "firearms",
        "cracker", "crackers", "firework", "fireworks", "explosive", "explosives",
        "lottery", "matka", "casino", "betting", "escort", "escorts",
        "ವೈನ್", "ವೈನ್ಸ್", "ಬಿಯರ್", "ಮದ್ಯ", "ಬಾರ್", "ತಂಬಾಕು", "ಸಿಗರೇಟ್", "ಪಟಾಕಿ", "ಲಾಟರಿ"
    };

    public static IReadOnlySet<string> All => Words;

    /// <summary>
    /// Whether the text holds one of the words, or one of <paramref name="more"/>, in any case, also with a digit
    /// beside it ("Wine2").
    /// </summary>
    public static bool IsIn(string text, IReadOnlySet<string>? more = null) =>
        LetterWordsOf(text).Any(word => Words.Contains(word) || more?.Contains(word) == true);

    /// <summary>
    /// The text's words in lower case, compatibility forms written out and accents left off: "Wíne" is "wine". A word
    /// is letters with their marks and digits: .NET's <c>\b</c> would cut a Kannada word at its vowel sign.
    /// </summary>
    public static IEnumerable<string> WordsOf(string text) =>
        Cut(text, character => char.IsLetterOrDigit(character) || IsMark(character));

    /// <summary>The same words cut at their digits, which are left out: "PG1" is "pg".</summary>
    public static IEnumerable<string> LetterWordsOf(string text) =>
        Cut(text, character => char.IsLetter(character) || IsMark(character));

    /// <summary>
    /// The text taken apart, without its accents (U+0300 to U+036F), and put together again: a Kannada vowel sign
    /// isn't one of them, and keeps its usual form.
    /// </summary>
    public static string WithoutAccents(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormKD).Where(letter => letter is < '\u0300' or > '\u036F'))
            .Normalize(NormalizationForm.FormC);

    private static IEnumerable<string> Cut(string text, Func<char, bool> belongs)
    {
        var word = new StringBuilder();
        // The signs of a trade mark go first: they would be written out as letters, "PG\u2122" as "pgtm".
        var unmarked = text.Replace('\u2122', ' ').Replace('\u2120', ' ');
        foreach (var character in WithoutAccents(VisibleText.WithoutJoiners(unmarked)))
        {
            if (belongs(character))
            {
                word.Append(char.ToLowerInvariant(character));
                continue;
            }
            if (word.Length > 0) yield return word.ToString();
            word.Clear();
        }
        if (word.Length > 0) yield return word.ToString();
    }

    private static bool IsMark(char character) => char.GetUnicodeCategory(character) is
        UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
}
