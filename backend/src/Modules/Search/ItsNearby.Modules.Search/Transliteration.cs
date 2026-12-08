using System.Text;

namespace ItsNearby.Modules.Search;

/// <summary>
/// 01 §3.2 step 4, DB-00.13: Kannada written in Latin letters the way people type it ("ನಲ್ಲಿ" is "nalli", "ಹತ್ತಿರ"
/// is "hattira", "ಬೆಂಗಳೂರು" is "bengalooru"), rule by rule. Long vowels are doubled (aa, ee, oo) as typed; the long e
/// and o are written e and o, as most people type them. Characters outside Kannada pass through. The other direction
/// (Latin to Kannada) is a dictionary lookup: the vocabulary's Kannada terms are compared through their Latin form
/// (<see cref="SoundKey"/>).
/// </summary>
public static class KannadaTransliterator
{
    private const char Virama = '್';
    private const char Anusvara = 'ಂ';
    private const char Visarga = 'ಃ';
    private const char Nukta = '಼';
    private const string InherentVowel = "a";

    private static readonly Dictionary<char, string> Consonants = new()
    {
        ['ಕ'] = "k",
        ['ಖ'] = "kh",
        ['ಗ'] = "g",
        ['ಘ'] = "gh",
        ['ಙ'] = "n",
        ['ಚ'] = "ch",
        ['ಛ'] = "chh",
        ['ಜ'] = "j",
        ['ಝ'] = "jh",
        ['ಞ'] = "ny",
        ['ಟ'] = "t",
        ['ಠ'] = "th",
        ['ಡ'] = "d",
        ['ಢ'] = "dh",
        ['ಣ'] = "n",
        ['ತ'] = "t",
        ['ಥ'] = "th",
        ['ದ'] = "d",
        ['ಧ'] = "dh",
        ['ನ'] = "n",
        ['ಪ'] = "p",
        ['ಫ'] = "ph",
        ['ಬ'] = "b",
        ['ಭ'] = "bh",
        ['ಮ'] = "m",
        ['ಯ'] = "y",
        ['ರ'] = "r",
        ['ಱ'] = "r",
        ['ಲ'] = "l",
        ['ವ'] = "v",
        ['ಶ'] = "sh",
        ['ಷ'] = "sh",
        ['ಸ'] = "s",
        ['ಹ'] = "h",
        ['ಳ'] = "l",
        ['ೞ'] = "l"
    };

    /// <summary>With a nukta: ಫ಼ is f and ಜ಼ is z (loanwords).</summary>
    private static readonly Dictionary<char, string> NuktaConsonants = new() { ['ಫ'] = "f", ['ಜ'] = "z" };

    private static readonly Dictionary<char, string> Vowels = new()
    {
        ['ಅ'] = "a",
        ['ಆ'] = "aa",
        ['ಇ'] = "i",
        ['ಈ'] = "ee",
        ['ಉ'] = "u",
        ['ಊ'] = "oo",
        ['ಋ'] = "ru",
        ['ೠ'] = "roo",
        ['ಎ'] = "e",
        ['ಏ'] = "e",
        ['ಐ'] = "ai",
        ['ಒ'] = "o",
        ['ಓ'] = "o",
        ['ಔ'] = "au"
    };

    private static readonly Dictionary<char, string> VowelSigns = new()
    {
        ['ಾ'] = "aa",
        ['ಿ'] = "i",
        ['ೀ'] = "ee",
        ['ು'] = "u",
        ['ೂ'] = "oo",
        ['ೃ'] = "ru",
        ['ೄ'] = "roo",
        ['ೆ'] = "e",
        ['ೇ'] = "e",
        ['ೈ'] = "ai",
        ['ೊ'] = "o",
        ['ೋ'] = "o",
        ['ೌ'] = "au"
    };

    /// <summary>
    /// The anusvara (ಂ) sounds as the nasal of the consonant after it: n before these ("ಬೆಂಗಳೂರು" is "bengalooru"),
    /// m before the labials and at the end of a word ("ಪ್ಲಂಬರ್" is "plambar").
    /// </summary>
    private const string ConsonantsAfterAnN = "ಕಖಗಘಙಚಛಜಝಞಟಠಡಢಣತಥದಧನ";

    /// <summary>The text with every Kannada letter written in Latin letters.</summary>
    public static string ToLatin(string text)
    {
        var latin = new StringBuilder(text.Length * 2);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (Consonants.TryGetValue(character, out var consonant))
                index = AppendSyllable(text, index, consonant, latin);
            else if (Vowels.TryGetValue(character, out var vowel))
                latin.Append(vowel);
            else if (character == Anusvara)
                latin.Append(index + 1 < text.Length && ConsonantsAfterAnN.Contains(text[index + 1]) ? 'n' : 'm');
            else if (character == Visarga)
                latin.Append('h');
            else if (!QueryText.IsKannada(character))
                latin.Append(character);
        }
        return latin.ToString();
    }

    /// <summary>A consonant and its vowel sign, virama or inherent vowel; returns the index last read.</summary>
    private static int AppendSyllable(string text, int index, string consonant, StringBuilder latin)
    {
        var next = index + 1;
        if (next < text.Length && text[next] == Nukta)
        {
            consonant = NuktaConsonants.GetValueOrDefault(text[index], consonant);
            next++;
        }
        latin.Append(consonant);
        if (next < text.Length && text[next] == Virama) return next;
        if (next < text.Length && VowelSigns.TryGetValue(text[next], out var vowelSign))
        {
            latin.Append(vowelSign);
            return next;
        }
        latin.Append(InherentVowel);
        return next - 1;
    }
}

/// <summary>
/// A spelling-tolerant key for Latin text, so variants that sound alike compare equal: "nalli" and "nali",
/// "hattira" and "hatira", "bengalooru" and "bengaluru", "phone" and "fone", "fan" and "fans". English plurals are
/// singular, aspirates lose their h, long vowels and doubled letters are single, w is v and z is j. Words are kept
/// apart by single spaces; only letters and digits stay.
/// </summary>
public static class SoundKey
{
    /// <summary>Shorter words ending in s are not plurals ("gas", "bus", "tvs").</summary>
    private const int MinPluralLength = 4;

    /// <summary>Plurals that add "es" ("switches", "brushes", "boxes", "glasses").</summary>
    private static readonly string[] EsPluralEndings = ["ches", "shes", "xes", "sses", "zes"];

    /// <summary>Applied in order: longer patterns first.</summary>
    private static readonly (string Pattern, string Replacement)[] Replacements =
    [
        ("chh", "c"), ("ch", "c"), ("sh", "s"), ("ph", "f"), ("bh", "b"), ("dh", "d"), ("th", "t"), ("kh", "k"),
        ("gh", "g"), ("jh", "j"), ("ck", "k"), ("w", "v"), ("z", "j"), ("q", "k"), ("x", "ks"),
        ("ee", "i"), ("ii", "i"), ("oo", "u"), ("uu", "u")
    ];

    /// <summary>The key of Latin text, or of Kannada text through <see cref="KannadaTransliterator"/>.</summary>
    public static string Of(string text)
    {
        var latin = KannadaTransliterator.ToLatin(text);
        var words = latin.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(KeyOfWord)
            .Where(key => key.Length > 0);
        return string.Join(' ', words);
    }

    private static string KeyOfWord(string word)
    {
        var key = SingularOf(new string(word.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray()));
        foreach (var (pattern, replacement) in Replacements)
            key = key.Replace(pattern, replacement, StringComparison.Ordinal);
        return WithoutDoubledLetters(key);
    }

    /// <summary>
    /// The English singular, by the regular rules only (category names are plural: "Fans", "Groceries"). Applied to
    /// queries and terms alike, so a rare wrong singular ("news") still matches its own word.
    /// </summary>
    private static string SingularOf(string word)
    {
        if (word.Length < MinPluralLength || !word.EndsWith('s') || word.EndsWith("ss", StringComparison.Ordinal))
            return word;
        if (word.EndsWith("ies", StringComparison.Ordinal)) return word[..^3] + "y";
        return EsPluralEndings.Any(ending => word.EndsWith(ending, StringComparison.Ordinal)) ? word[..^2] : word[..^1];
    }

    private static string WithoutDoubledLetters(string key)
    {
        var single = new StringBuilder(key.Length);
        foreach (var character in key)
        {
            if (single.Length == 0 || single[^1] != character || char.IsAsciiDigit(character))
                single.Append(character);
        }
        return single.ToString();
    }
}
