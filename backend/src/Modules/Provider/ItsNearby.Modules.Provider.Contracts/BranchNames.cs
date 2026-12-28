using System.Text;
using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// A branch named with its business (ST-051 design §21; UX §19, search-relevance §18). When one name holds the other
/// as whole words, the one that holds it says both; otherwise both are joined, the business first. A card named only
/// "Koramangala" wouldn't say whose it is, and a search for the business should find each of its branches. Words are
/// compared after NFKC and an invariant case fold. A word is a run of letters, combining marks and digits, so a
/// Kannada vowel sign or virama stays inside its word; joiners (ZWJ, ZWNJ) are ignored, as search ignores them.
/// </summary>
public static partial class BranchNames
{
    /// <summary>A card's joiner: a spaced en dash, which screen readers pass over at their default level.</summary>
    public const string CardJoiner = " – ";

    /// <summary>The search document's title joiner: a word break.</summary>
    public const string TitleJoiner = " ";

    /// <summary>
    /// Names that may be missing, as the Kannada ones: a missing name gives the other; both missing give null.
    /// </summary>
    public static string? CombineAny(string? businessName, string? branchName, string joiner) =>
        businessName is null || branchName is null
            ? businessName ?? branchName
            : Combine(businessName, branchName, joiner);

    /// <summary>The business's and the branch's names as one.</summary>
    public static string Combine(string businessName, string branchName, string joiner) =>
        Show(PartsToShow(businessName, branchName), businessName, branchName, joiner);

    /// <summary>
    /// Which names say both: the one that holds the other as whole words (the business's when they're the same), or
    /// both. A name with no words holds nothing and is held by any name.
    /// </summary>
    public static NameParts PartsToShow(string businessName, string branchName)
    {
        var businessWords = WordsOf(businessName);
        var branchWords = WordsOf(branchName);
        if (HoldsRun(businessWords, branchWords)) return NameParts.Business;
        return HoldsRun(branchWords, businessWords) ? NameParts.Branch : NameParts.Both;
    }

    /// <summary>The names <paramref name="parts"/> picks; both are joined, the business first.</summary>
    public static string Show(NameParts parts, string businessName, string branchName, string joiner) => parts switch
    {
        NameParts.Business => businessName,
        NameParts.Branch => branchName,
        _ => businessName + joiner + branchName
    };

    /// <summary>The words of a name or an address, compared as above; for this module only.</summary>
    internal static string[] WordsOf(string name) =>
        WordRegex().Matches(FormatCharacterRegex().Replace(name.Normalize(NormalizationForm.FormKC), "")
                .ToLowerInvariant())
            .Select(word => word.Value).ToArray();

    /// <summary>Whether <paramref name="run"/> appears in <paramref name="words"/> as consecutive words.</summary>
    private static bool HoldsRun(string[] words, string[] run)
    {
        for (var start = 0; start + run.Length <= words.Length; start++)
        {
            if (words.AsSpan(start, run.Length).SequenceEqual(run)) return true;
        }
        return false;
    }

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"\p{Cf}", RegexOptions.CultureInvariant)]
    private static partial Regex FormatCharacterRegex();
}

/// <summary>Which of a business's and a branch's names a combined name shows.</summary>
public enum NameParts
{
    Business,
    Branch,
    Both
}
