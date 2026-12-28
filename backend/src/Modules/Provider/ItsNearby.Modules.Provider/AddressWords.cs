using System.Collections.Frozen;
using System.Text.RegularExpressions;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Whether two public addresses in one locality are written about the same place (PROV-01.1 "address token similarity";
/// ST-119 design §2.4). Compared by whole words, not letters: "No. 12, 5th Cross Rd" and "12, 5 Cross Road" are one
/// place, while "12 Main Road" and "21 Main Road" are two.
/// </summary>
internal static partial class AddressWords
{
    /// <summary>The words both have, over all the words they have (provisional; design §2.4).</summary>
    public const double AlikeShare = 0.6;

    /// <summary>Fewer say too little: every "Main Road" would be one place.</summary>
    public const int FewestShared = 3;

    private static readonly FrozenDictionary<string, string> InFull = new Dictionary<string, string>
    {
        ["rd"] = "road", ["st"] = "street", ["mn"] = "main", ["crs"] = "cross", ["ft"] = "feet", ["blk"] = "block",
        ["stg"] = "stage", ["ph"] = "phase", ["sec"] = "sector", ["flr"] = "floor", ["bldg"] = "building",
        ["apts"] = "apartments", ["opp"] = "opposite", ["nr"] = "near"
    }.ToFrozenDictionary();

    // Written or left out as it comes, on the same place.
    private static readonly FrozenSet<string> TellingNothing =
        new[] { "no", "shop", "the", "bengaluru", "bangalore", "karnataka", "india" }.ToFrozenSet();

    /// <param name="first">An address.</param>
    /// <param name="second">Another, in the same locality.</param>
    /// <param name="localityNames">
    /// The locality's names: both addresses may end with them, which says nothing about the place in it.
    /// </param>
    public static bool AreAlike(string first, string second, IEnumerable<string> localityNames)
    {
        var names = localityNames.Select(name => WordsOf(name).ToArray()).ToList();
        var ofFirst = WordsWithin(names, first);
        var ofSecond = WordsWithin(names, second);
        var shared = ofFirst.Count(ofSecond.Contains);
        return shared >= FewestShared
            && (double)shared / (ofFirst.Count + ofSecond.Count - shared) >= AlikeShare
            && !(HasOwnNumber(ofFirst, ofSecond) && HasOwnNumber(ofSecond, ofFirst));
    }

    /// <summary>
    /// The address's words without the locality's. A number is the locality's only beside the word it has in the name:
    /// in Koramangala 5th Block, "5th Block" says nothing and "5th Cross" says which street.
    /// </summary>
    private static HashSet<string> WordsWithin(List<string[]> localityNames, string address)
    {
        var ofLocality = localityNames.SelectMany(name => name).ToHashSet();
        var besideInLocality = localityNames.SelectMany(PairsOf).ToHashSet();
        var words = WordsOf(address).ToArray();
        var pairs = PairsOf(words).Select(besideInLocality.Contains).ToArray();
        bool IsLocalityNumber(int index) => (index > 0 && pairs[index - 1]) || (index < pairs.Length && pairs[index]);
        return words.Where((word, index) => IsNumber(word) ? !IsLocalityNumber(index) : !ofLocality.Contains(word))
            .ToHashSet();
    }

    private static IEnumerable<(string First, string Second)> PairsOf(string[] words) => words.Zip(words.Skip(1));

    /// <summary>A number the other hasn't. When both have one, they are two doors of one street.</summary>
    private static bool HasOwnNumber(HashSet<string> words, HashSet<string> others) =>
        words.Any(word => IsNumber(word) && !others.Contains(word));

    private static bool IsNumber(string word) => char.IsAsciiDigit(word[0]);

    /// <summary>The words that say where, each in one spelling: "5th" is "5", and "rd" is "road".</summary>
    private static IEnumerable<string> WordsOf(string text) =>
        BranchNames.WordsOf(text)
            .Select(word => OrdinalRegex().Replace(word, "$1")).Select(word => InFull.GetValueOrDefault(word, word))
            .Where(word => !TellingNothing.Contains(word) && !PincodeRegex().IsMatch(word));

    [GeneratedRegex(@"\A([0-9]+)(st|nd|rd|th)\z", RegexOptions.CultureInvariant)]
    private static partial Regex OrdinalRegex();

    [GeneratedRegex(@"\A5[0-9]{5}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PincodeRegex();
}
