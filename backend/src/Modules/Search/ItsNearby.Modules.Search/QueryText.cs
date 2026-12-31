using System.Globalization;
using System.Text;

namespace ItsNearby.Modules.Search;

/// <summary>What a query word is written in (01 §3.2 step 3).</summary>
public enum TokenScript
{
    /// <summary>Latin letters only: English, or Kannada typed in Latin letters ("nalli").</summary>
    Latin,

    /// <summary>Kannada letters only.</summary>
    Kannada,

    /// <summary>Digits, with the <c>. - /</c> kept inside them ("1.5", "2/3").</summary>
    Number,

    /// <summary>Latin letters and digits: a model number or a measure ("hs-1200", "1200mm").</summary>
    Alphanumeric,

    /// <summary>Kannada and Latin letters in one word.</summary>
    Mixed,

    /// <summary>Letters of another script (Devanagari, Tamil): kept as keywords, not understood in V1.</summary>
    Other
}

/// <summary>One word of a normalised query.</summary>
public sealed record QueryToken(string Text, TokenScript Script);

/// <summary>
/// 01 §3.2 steps 2 and 3: a raw query made comparable with indexed text (search.normalize_search_text in migration
/// 0017 does the same NFKC, zero-width removal, lower case and spacing), then split into words. Pure functions.
/// </summary>
public static class QueryText
{
    /// <summary>
    /// Units a number is joined to (01 §3.2 step 2: "1200 mm" = "1200mm", "1.5 ton" = "1.5ton"), so a measure is one
    /// word on both sides. "in" is left out: "2 in 1" is not a measure.
    /// </summary>
    private static readonly HashSet<string> Units = new(StringComparer.Ordinal)
    {
        "mm", "cm", "m", "km", "inch", "ft", "sqft", "kg", "g", "gm", "gram", "l", "ltr", "litre", "liter", "ml",
        "ton", "tonne", "w", "watt", "kw", "v", "volt", "hp", "mah", "gb", "tb"
    };

    /// <summary>
    /// Kept between letters or digits of a word with a digit (model numbers: "hs-1200", "1.5", "2/3"), a word break
    /// elsewhere ("mixer/grinder" is "mixer grinder", "a/c" is "a c").
    /// </summary>
    private static readonly char[] InnerPunctuation = ['-', '.', '/'];

    private const char KannadaDigitZero = '೦';
    private const char KannadaDigitNine = '೯';

    /// <summary>
    /// NFKC; Latin accents dropped (as unaccent does); lower case; control characters, zero-width joiners and other
    /// invisible format characters, emoji and symbols removed; Kannada digits as ASCII digits; punctuation removed
    /// except <c>- . /</c> inside a word with a digit (model numbers); apostrophes dropped inside a word ("men's"
    /// is "mens"); single spaces; a number joined to the unit after it.
    /// </summary>
    public static string Normalize(string raw)
    {
        var folded = FoldCharacters(raw);
        var words = SplitWords(folded).SelectMany(WordsOfModelNumberOrPhrase).ToList();
        return string.Join(' ', JoinUnits(words));
    }

    /// <summary>The words of a normalised query, each with its script.</summary>
    public static IReadOnlyList<QueryToken> Tokenize(string normalizedQuery) =>
        normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new QueryToken(word, ScriptOf(word)))
            .ToList();

    public static TokenScript ScriptOf(string word)
    {
        var hasKannada = word.Any(IsKannada);
        var hasLatin = word.Any(IsLatinLetter);
        var hasDigit = word.Any(char.IsAsciiDigit);
        return (hasKannada, hasLatin, hasDigit) switch
        {
            (true, true, _) => TokenScript.Mixed,
            (true, false, _) => TokenScript.Kannada,
            (false, true, true) => TokenScript.Alphanumeric,
            (false, true, false) => TokenScript.Latin,
            _ => word.Any(char.IsLetter) ? TokenScript.Other : TokenScript.Number
        };
    }

    /// <summary>The Kannada block, U+0C80–U+0CFF: letters, vowel signs, virama and digits.</summary>
    public static bool IsKannada(char character) => character is >= 'ಀ' and <= '೿';

    /// <summary>
    /// A Latin letter: A to Z, or a letter of Latin-1 Supplement and Latin Extended-A/B (U+00C0–U+024F, such as "ß"
    /// or "ø", which keep their form when accents are dropped).
    /// </summary>
    private static bool IsLatinLetter(char character) =>
        char.IsAsciiLetter(character) || (character is >= 'À' and <= 'ɏ' && char.IsLetter(character));

    private static string FoldCharacters(string raw)
    {
        var kept = new StringBuilder(raw.Length);
        foreach (var rune in raw.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category == UnicodeCategory.Control)
                kept.Append(' ');
            else if (!IsDropped(rune, category))
                kept.Append(rune.ToString());
        }
        var composed = kept.ToString().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        return new string(composed.Select(AsciiDigitOf).ToArray());
    }

    /// <summary>
    /// Latin combining accents (U+0300–U+036F; Kannada vowel signs are outside it), invisible format characters (the
    /// zero-width joiners Kannada keyboards type inconsistently, NFKC keeps them), emoji and other symbols (a broken
    /// surrogate arrives as U+FFFD, a symbol), private-use and unassigned characters.
    /// </summary>
    private static bool IsDropped(Rune rune, UnicodeCategory category) =>
        rune.Value is >= 0x0300 and <= 0x036F
        || category is UnicodeCategory.Format or UnicodeCategory.OtherSymbol or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned;

    private static char AsciiDigitOf(char character) =>
        character is >= KannadaDigitZero and <= KannadaDigitNine
            ? (char)('0' + (character - KannadaDigitZero))
            : character;

    private static List<string> SplitWords(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (IsWordCharacter(character) || IsKeptInside(text, index))
            {
                word.Append(character);
                continue;
            }
            if (IsApostrophe(character) && word.Length > 0) continue;
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }
        if (word.Length > 0) words.Add(word.ToString());
        return words;
    }

    /// <summary>
    /// A number followed by a unit of <see cref="Units"/>, typed joined ("9w", "1200mm") or joined by
    /// <see cref="JoinUnits"/> ("1.5 ton"): a measure, never a model number (ST-060 design §23.14 item 4).
    /// </summary>
    public static bool IsMeasure(string word)
    {
        var unitStart = word.Length;
        while (unitStart > 0 && char.IsAsciiLetter(word[unitStart - 1])) unitStart--;
        return unitStart > 0 && unitStart < word.Length && ScriptOf(word[..unitStart]) == TokenScript.Number
            && Units.Contains(word[unitStart..]);
    }

    /// <summary>01 §3.2 step 2: punctuation stays only inside alphanumeric tokens (model numbers).</summary>
    private static IEnumerable<string> WordsOfModelNumberOrPhrase(string word) =>
        word.Any(char.IsAsciiDigit) ? [word] : word.Split(InnerPunctuation, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A letter, a digit or a mark on one, such as a Kannada vowel sign.</summary>
    internal static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character)
            is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static bool IsKeptInside(string text, int index) =>
        InnerPunctuation.Contains(text[index]) && index > 0 && index < text.Length - 1
        && IsWordCharacter(text[index - 1]) && IsWordCharacter(text[index + 1]);

    private static bool IsApostrophe(char character) => character is '\'' or '’';

    private static IEnumerable<string> JoinUnits(List<string> words)
    {
        for (var index = 0; index < words.Count; index++)
        {
            var isMeasure = index + 1 < words.Count && ScriptOf(words[index]) == TokenScript.Number
                && Units.Contains(words[index + 1]);
            if (!isMeasure)
            {
                yield return words[index];
                continue;
            }
            yield return words[index] + words[index + 1];
            index++;
        }
    }
}
