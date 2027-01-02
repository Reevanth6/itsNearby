using System.Globalization;
using System.Text;

namespace ItsNearby.SharedKernel;

/// <summary>What kind of text is read, as a word that is innocent in one is not in another (BUG-100 design §4).</summary>
public enum TextScope
{
    /// <summary>A name, a description or a label: the whole list.</summary>
    General,

    /// <summary>An item's texts: "bar" is also a bar of soap.</summary>
    Item,

    /// <summary>An address: "next to Sri Sai Wines" is a landmark.</summary>
    Address
}

/// <summary>
/// Finds the words in a shop's text that staff must see before customers do (BUG-100, DEC-132, 08 §3.26):
/// <see cref="BarredWords"/> and the lists here. It reads more spellings than <see cref="BarredWords.WordsOf"/>, which
/// must stay as it is, because the starter listings' keys are made with it. Holds no state.
/// </summary>
public static class ScreenedText
{
    /// <summary>Goes up with each change to a list, here or in <see cref="BarredWords"/>; a test holds them.</summary>
    public const int Version = 1;

    private const int ShortestSpelledWord = 3;

    private static readonly string[] MoreWords =
    [
        "whisky", "whiskey", "whiskies", "whiskeys", "rum", "rums", "vodka", "vodkas", "brandy", "brandies", "gin",
        "gins", "tequila", "bourbon", "cognac", "champagne", "feni", "taverns",
        "bidi", "bidis", "beedies", "gutkha", "gutkhas", "khaini", "hookahs", "nicotine", "snuff", "cheroot", "cheroots",
        "vaping",
        "pistol", "pistols", "rifle", "rifles", "revolver", "revolvers", "shotgun", "shotguns", "airgun", "airguns",
        "grenade", "grenades", "firecracker", "firecrackers", "dynamite", "detonator", "detonators",
        "lotteries", "casinos", "gambling", "satta", "bookie", "bookies",
        "porn", "erotic",
        "ganja", "cannabis", "marijuana", "charas", "hashish", "opium", "heroin", "cocaine", "ketamine", "morphine",
        "codeine", "tramadol", "alprazolam", "diazepam", "antibiotic", "antibiotics",
        "cyanide", "arsenic",
        "pangolin", "shahtoosh",
        "moneylender", "moneylenders", "moneylending",
        "ವಿಸ್ಕಿ", "ರಮ್", "ಬ್ರಾಂಡಿ", "ವೋಡ್ಕಾ", "ಬೀಡಿ", "ಗುಟ್ಕಾ", "ಹುಕ್ಕಾ", "ಬಂದೂಕು", "ಪಿಸ್ತೂಲು", "ಜೂಜು", "ಬೆಟ್ಟಿಂಗ್", "ಮಟ್ಕಾ",
        "ಗಾಂಜಾ"
    ];

    /// <summary>Mostly innocent in an item, which names the goods as well when it isn't.</summary>
    private static readonly string[] NotInItems =
        ["bar", "bars", "arms", "pub", "pubs", "spirits", "brewing", "champagne", "ಬಾರ್"];

    /// <summary>The places an address is beside.</summary>
    private static readonly string[] NotInAddresses =
    [
        "wine", "wines", "winery", "wineries", "liquor", "liquors", "distillery", "distilleries", "brewery",
        "breweries", "microbrewery", "brewhouse", "brewhouses", "brewpub", "brewpubs", "gastropub", "gastropubs", "bar",
        "bars", "pub", "pubs", "tavern", "taverns", "taproom", "biergarten", "casino", "arms", "gun",
        "ವೈನ್", "ವೈನ್ಸ್", "ಮದ್ಯ", "ಬಾರ್"
    ];

    /// <summary>A word that counts only beside one of these: a clay matka, a cream cracker, a glue gun. In items.</summary>
    private static readonly Dictionary<string, string[]> CountsInItemsBeside = new(StringComparer.Ordinal)
    {
        ["matka"] = ["satta", "number", "numbers", "result", "results", "kalyan", "game"],
        ["cracker"] = ["fire", "diwali", "deepavali", "festival", "sivakasi", "sound"],
        ["crackers"] = ["fire", "diwali", "deepavali", "festival", "sivakasi", "sound"],
        ["gun"] = ["air", "shot", "machine", "hand", "pellet", "licence", "license", "dealer"],
        ["guns"] = ["air", "shot", "machine", "hand", "pellet", "licence", "license", "dealer"],
        ["escort"] = ["service", "services", "girl", "girls", "female", "agency"],
        ["escorts"] = ["service", "services", "girl", "girls", "female", "agency"]
    };

    /// <summary>Two words that are barred together, in every scope.</summary>
    private static readonly Dictionary<string, BarredPair> BarredAfter = new(StringComparer.Ordinal)
    {
        ["masala"] = new("pan masala", ["pan", "paan"]),
        ["loan"] = new("loan", ["personal", "gold", "instant", "payday", "cash"]),
        ["loans"] = new("loan", ["personal", "gold", "instant", "payday", "cash"])
    };

    /// <summary>A word that doesn't count beside one of these, in every scope: a wine glass, a rum cake.</summary>
    private static readonly Dictionary<string, string[]> InnocentBeside = new(StringComparer.Ordinal)
    {
        ["wine"] = ["glass", "glasses", "rack", "opener", "colour", "color"],
        ["beer"] = ["mug", "mugs", "glass", "glasses", "opener"],
        ["rum"] = ["cake", "cakes", "ball", "balls"],
        ["cigarette"] = ["lighter", "lighters"],
        ["pistol"] = ["water", "toy"],
        ["pistols"] = ["water", "toy"]
    };

    /// <summary>
    /// How a Kannada word goes on after a listed one: the plural and the cases. Anything else is another word, as
    /// "ಬಾರ್ಬರ್", a barber, is no "ಬಾರ್".
    /// </summary>
    private static readonly string[] KannadaEndings = ["ಗಳ", "ಗೆ", "ನ"];

    /// <summary>The same after a vowel; after a bare consonant they make another word: "ರಮ್ಯ" is a name.</summary>
    private static readonly string[] KannadaEndingsAfterVowel = ["ಯ", "ದ", "ವ", "ಕ್ಕೆ"];

    private const char KannadaVirama = '್';
    private const char FirstKannada = 'ಀ';
    private const char LastKannada = '೿';

    /// <summary>Letters of other alphabets that look like ours, in lower case.</summary>
    private static readonly Dictionary<char, char> LookAlikes = new()
    {
        ['а'] = 'a', ['в'] = 'b', ['е'] = 'e', ['і'] = 'i', ['ј'] = 'j', ['к'] = 'k',
        ['м'] = 'm', ['н'] = 'h', ['о'] = 'o', ['р'] = 'p', ['с'] = 'c', ['т'] = 't',
        ['у'] = 'y', ['х'] = 'x', ['ѕ'] = 's',
        ['α'] = 'a', ['β'] = 'b', ['ε'] = 'e', ['η'] = 'n', ['ι'] = 'i', ['κ'] = 'k',
        ['ν'] = 'v', ['ο'] = 'o', ['ρ'] = 'p', ['τ'] = 't', ['υ'] = 'u', ['χ'] = 'x',
        ['ı'] = 'i', ['ɡ'] = 'g'
    };

    /// <summary>Digits written for letters; a 1 is read both as an i and as an l.</summary>
    private static readonly Dictionary<char, char> DigitLetters = new()
    {
        ['0'] = 'o', ['1'] = 'i', ['3'] = 'e', ['4'] = 'a', ['5'] = 's', ['7'] = 't', ['8'] = 'b'
    };

    private static readonly Dictionary<TextScope, HashSet<string>> WordsOfScope = new()
    {
        [TextScope.General] = ListWithout([]),
        [TextScope.Item] = ListWithout(NotInItems),
        [TextScope.Address] = ListWithout(NotInAddresses)
    };

    private static readonly Dictionary<TextScope, string[]> KannadaWordsOfScope =
        WordsOfScope.ToDictionary(scope => scope.Key, scope => scope.Value.Where(IsKannada).ToArray());

    /// <summary>All that decides here, for the test of <see cref="Version"/>.</summary>
    public static IEnumerable<string> Lists =>
        WordsOfScope.SelectMany(scope => scope.Value.Select(word => $"{scope.Key}:{word}"))
            .Concat(PairsOf(nameof(CountsInItemsBeside), CountsInItemsBeside))
            .Concat(PairsOf(nameof(BarredAfter), BarredAfter.ToDictionary(pair => pair.Key, pair => pair.Value.FirstWords)))
            .Concat(PairsOf(nameof(InnocentBeside), InnocentBeside))
            .Concat(KannadaEndings).Concat(KannadaEndingsAfterVowel)
            .Concat(LookAlikes.Concat(DigitLetters).Select(pair => $"{pair.Key}={pair.Value}"));

    /// <summary>
    /// The barred words the text holds, as the list writes them, each once and in the text's order. Empty for a text
    /// that may be shown.
    /// </summary>
    public static IReadOnlyList<string> WordsFoundIn(string text, TextScope scope)
    {
        var tokens = TokensOf(text).Select(ReadingsOf).ToList();
        var found = new List<string>();
        for (var index = 0; index < tokens.Count; index++)
        {
            var before = index > 0 ? tokens[index - 1] : [];
            var after = index + 1 < tokens.Count ? tokens[index + 1] : [];
            if (WordFoundIn(tokens[index], before, after, scope) is { } word && !found.Contains(word)) found.Add(word);
        }
        return found;
    }

    private static string? WordFoundIn(string[] readings, string[] before, string[] after, TextScope scope)
    {
        foreach (var reading in readings)
        {
            if (BarredAfter.TryGetValue(reading, out var pair) && before.Any(pair.FirstWords.Contains))
                return pair.Found;
            if (ListedWordOf(reading, scope) is not { } word) continue;
            if (InnocentBeside.TryGetValue(word, out var innocent) && before.Concat(after).Any(innocent.Contains))
                continue;
            if (scope == TextScope.Item && CountsInItemsBeside.TryGetValue(word, out var telling)
                && !before.Concat(after).Any(telling.Contains))
                continue;
            return word;
        }
        return null;
    }

    private static string? ListedWordOf(string reading, TextScope scope)
    {
        if (WordsOfScope[scope].Contains(reading)) return reading;
        return IsKannada(reading)
            ? KannadaWordsOfScope[scope].FirstOrDefault(word => IsWithEnding(reading, word))
            : null;
    }

    private static bool IsWithEnding(string reading, string word)
    {
        if (!reading.StartsWith(word, StringComparison.Ordinal)) return false;
        var rest = reading[word.Length..];
        return KannadaEndings.Any(ending => rest.StartsWith(ending, StringComparison.Ordinal))
               || (word[^1] != KannadaVirama
                   && KannadaEndingsAfterVowel.Any(ending => rest.StartsWith(ending, StringComparison.Ordinal)));
    }

    /// <summary>
    /// How a run of letters and digits can be read: as its letters alone ("beer2"), and with its digits as letters
    /// ("b33r").
    /// </summary>
    private static string[] ReadingsOf(string token)
    {
        if (!token.Any(char.IsDigit)) return [token];
        var letters = new string(token.Select(character => char.IsDigit(character) ? ' ' : character).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (letters.Length == 0) return [];
        return [.. letters, WithDigitsAsLetters(token), WithDigitsAsLetters(token.Replace('1', 'l'))];
    }

    private static string WithDigitsAsLetters(string token) =>
        new(token.Select(character => DigitLetters.GetValueOrDefault(character, character)).ToArray());

    /// <summary>
    /// The text's runs of letters and digits, folded to plain lower-case letters. Single characters that follow each
    /// other are one run: "b e e r", "b.e.e.r".
    /// </summary>
    private static IEnumerable<string> TokensOf(string text)
    {
        var singles = new StringBuilder();
        foreach (var token in new string(Folded(text).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length == 1)
            {
                singles.Append(token);
                continue;
            }
            if (singles.Length >= ShortestSpelledWord) yield return singles.ToString();
            singles.Clear();
            yield return token;
        }
        if (singles.Length >= ShortestSpelledWord) yield return singles.ToString();
    }

    /// <summary>The text with everything but letters, their marks and digits as a space.</summary>
    private static IEnumerable<char> Folded(string text)
    {
        foreach (var character in BarredWords.WithoutAccents(VisibleText.WithoutJoiners(text)))
        {
            var lower = char.ToLowerInvariant(character);
            yield return LookAlikes.TryGetValue(lower, out var letter) ? letter
                : char.IsLetterOrDigit(lower) || IsMark(lower) ? lower : ' ';
        }
    }

    private static bool IsMark(char character) => char.GetUnicodeCategory(character) is
        UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static bool IsKannada(string word) => word[0] is >= FirstKannada and <= LastKannada;

    /// <summary>What a pair is reported as, and the words that make it one when they come first.</summary>
    private sealed record BarredPair(string Found, string[] FirstWords);

    private static HashSet<string> ListWithout(string[] leftOut) =>
        BarredWords.All.Concat(MoreWords).Except(leftOut).ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> PairsOf(string list, Dictionary<string, string[]> pairs) =>
        pairs.SelectMany(pair => pair.Value.Select(beside => $"{list}:{pair.Key}:{beside}"));
}
