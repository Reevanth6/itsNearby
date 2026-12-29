using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The words of the catalog's own terms: category names and aliases, what categories rent out, and synonyms. They say
/// which words of a query mean something, and which word a misspelt one was meant to be (BUG-007, DEC-110; design
/// Docs/design/BUG-007-second-look.md §3.1). Built once per vocabulary and immutable, so queries share it without
/// locks.
/// </summary>
public sealed class CatalogWords
{
    /// <summary>A shorter word is one edit away from too many others ("soda" and "sofa").</summary>
    public const int MinCorrectedLength = 5;

    /// <summary>From this length a word may differ by two edits ("refrijerater").</summary>
    public const int LongWordLength = 8;

    /// <summary>Every word as it is written, misspellings and all: none of these is corrected.</summary>
    private readonly HashSet<string> writtenWords;

    /// <summary>How the words that name something sound.</summary>
    private readonly HashSet<string> namingSounds;

    /// <summary>The Latin words worth correcting to, by first letter: people rarely mistype it.</summary>
    private readonly ILookup<char, CatalogWord> correctionsByFirstLetter;

    public CatalogWords(SearchVocabulary source)
    {
        var categoryTerms = source.Categories.SelectMany(TermsOf).ToList();
        var correctTerms = categoryTerms
            .Concat(source.Synonyms.Where(synonym => !IsMisspelt(synonym)).Select(synonym => synonym.Term))
            .Concat(source.Synonyms.SelectMany(synonym => synonym.ExpandsTo))
            .ToList();
        var synonymTerms = source.Synonyms.Select(synonym => synonym.Term);
        writtenWords = correctTerms.Concat(synonymTerms).SelectMany(WordsOf).ToHashSet(StringComparer.Ordinal);
        namingSounds = categoryTerms
            .Concat(source.Synonyms.Where(NamesSomething).SelectMany(synonym => synonym.ExpandsTo.Append(synonym.Term)))
            .SelectMany(WordsOf).Select(SoundKey.Of).ToHashSet(StringComparer.Ordinal);
        correctionsByFirstLetter = correctTerms
            .SelectMany(term => WordsOf(term).Distinct(StringComparer.Ordinal))
            .Where(word => word.Length >= MinCorrectedLength - 1 && QueryText.ScriptOf(word) == TokenScript.Latin)
            .GroupBy(word => word, StringComparer.Ordinal)
            .Select(same => new CatalogWord(same.Key, same.Count()))
            .ToLookup(word => word.Text[0]);
    }

    /// <summary>
    /// Whether the word names something the catalog has, in any spelling that sounds the same. "Shop", "near" and
    /// "rent" name nothing.
    /// </summary>
    public bool Knows(string word) => namingSounds.Contains(SoundKey.Of(word));

    /// <summary>
    /// The catalog's word that a Latin word misspells, or null: the same first letter, and one edit away, or two for a
    /// long word (a letter added, dropped, changed, or swapped with its neighbour). The nearest wins; of equals, the
    /// word in more terms, then the alphabet's first, so a query always gives the same answer.
    /// </summary>
    public string? CorrectionOf(string word)
    {
        if (word.Length < MinCorrectedLength || writtenWords.Contains(word)
            || QueryText.ScriptOf(word) != TokenScript.Latin) return null;
        var maxEdits = word.Length >= LongWordLength ? 2 : 1;
        return correctionsByFirstLetter[word[0]]
            .Where(known => Math.Abs(known.Text.Length - word.Length) <= maxEdits)
            .Select(known => (known.Text, known.TermCount, Edits: EditsBetween(word, known.Text)))
            .Where(known => known.Edits <= maxEdits)
            .OrderBy(known => known.Edits)
            .ThenByDescending(known => known.TermCount)
            .ThenBy(known => known.Text, StringComparer.Ordinal)
            .Select(known => known.Text)
            .FirstOrDefault();
    }

    /// <summary>
    /// The optimal string alignment distance: how many single-letter edits turn one word into the other. Three rows,
    /// as a swap looks two back.
    /// </summary>
    internal static int EditsBetween(string from, string to)
    {
        var beforePrevious = new int[to.Length + 1];
        var previous = Enumerable.Range(0, to.Length + 1).ToArray();
        var current = new int[to.Length + 1];
        for (var row = 1; row <= from.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= to.Length; column++)
            {
                var change = from[row - 1] == to[column - 1] ? 0 : 1;
                current[column] = Math.Min(Math.Min(previous[column] + 1, current[column - 1] + 1),
                    previous[column - 1] + change);
                var isSwap = row > 1 && column > 1
                    && from[row - 1] == to[column - 2] && from[row - 2] == to[column - 1];
                if (isSwap) current[column] = Math.Min(current[column], beforePrevious[column - 2] + 1);
            }
            (beforePrevious, previous, current) = (previous, current, beforePrevious);
        }
        return previous[to.Length];
    }

    private static IEnumerable<string> TermsOf(VocabularyCategory category) =>
        category.Aliases.Select(alias => alias.Text)
            .Concat(category.RentedItems.Select(item => item.Term))
            .Append(category.NameEn)
            .Append(category.NameKn ?? "");

    private static string[] WordsOf(string term) =>
        QueryText.Normalize(term).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Never a correction: "bakary", "ripeari".</summary>
    private static bool IsMisspelt(VocabularySynonym synonym) =>
        synonym.Kind is SynonymKinds.Spelling or SynonymKinds.Transliteration;

    private static bool NamesSomething(VocabularySynonym synonym) =>
        synonym.Kind is not (SynonymKinds.Filler or SynonymKinds.Rental or SynonymKinds.Shop);

    private sealed record CatalogWord(string Text, int TermCount);
}
