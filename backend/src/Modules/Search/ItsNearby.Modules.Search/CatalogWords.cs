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

    /// <summary>
    /// From this length a word may differ by two edits ("refrijerater"). At 8 and 9 letters, more words of the
    /// relevance seed became another word ("emulsion" became "emission") than were put right.
    /// </summary>
    public const int LongWordLength = 10;

    /// <summary>They are in the catalog's terms ("wedding and party wear") and name nothing.</summary>
    private static readonly string[] JoiningWords =
        ["and", "at", "by", "for", "in", "of", "on", "or", "the", "to", "with"];

    /// <summary>
    /// They say that things are wanted, and not which: "personal care products", "milk products" (BUG-091). Only words
    /// that leave the same things without them: "painting supplies" and "mobile accessories" are others than
    /// "painting" and "mobile". Matched as written (a normalised query's words are in lower case), so no name that
    /// sounds like one is taken for it.
    /// </summary>
    private static readonly HashSet<string> GeneralWords =
        new(["product", "products", "item", "items", "thing", "things"], StringComparer.Ordinal);

    /// <summary>Every word as it is written, misspellings and all: none of these is corrected.</summary>
    private readonly HashSet<string> writtenWords;

    /// <summary>How the words that name something sound, and those that name nothing.</summary>
    private readonly HashSet<string> namingSounds;
    private readonly HashSet<string> commonSounds;

    /// <summary>The Latin words worth correcting to, by first letter: people rarely mistype it.</summary>
    private readonly ILookup<char, CatalogWord> correctionsByFirstLetter;

    public CatalogWords(SearchVocabulary source)
    {
        var categoryTerms = source.Categories.SelectMany(TermsOf).ToList();
        var correctTerms = categoryTerms
            .Concat(source.Synonyms.Where(synonym => !IsMisspelt(synonym))
                .Select(synonym => new CatalogTerm(synonym.Term, IsKannada(synonym.Locale))))
            .Concat(source.Synonyms.SelectMany(synonym => synonym.ExpandsTo)
                .Select(meaning => new CatalogTerm(meaning, IsKannada: false)))
            .ToList();
        writtenWords = correctTerms.Select(term => term.Text).Concat(source.Synonyms.Select(synonym => synonym.Term))
            .SelectMany(WordsOf).ToHashSet(StringComparer.Ordinal);
        commonSounds = SoundsOf(source.Synonyms.Where(synonym => !NamesSomething(synonym))
            .Select(synonym => synonym.Term).Concat(JoiningWords));
        namingSounds = SoundsOf(categoryTerms.Select(term => term.Text).Concat(source.Synonyms.Where(NamesSomething)
            .SelectMany(synonym => synonym.ExpandsTo.Append(synonym.Term))));
        namingSounds.ExceptWith(commonSounds);
        correctionsByFirstLetter = correctTerms
            .SelectMany(term => WordsOf(term.Text).Distinct(StringComparer.Ordinal)
                .Select(word => (Text: word, term.IsKannada)))
            .Where(word => word.Text.Length >= MinCorrectedLength - 1
                && QueryText.ScriptOf(word.Text) == TokenScript.Latin)
            .GroupBy(word => word.Text, StringComparer.Ordinal)
            .Select(same => new CatalogWord(same.Key, same.Count(), IsKannada: same.All(word => word.IsKannada)))
            .ToLookup(word => word.Text[0]);
    }

    /// <summary>
    /// Whether the word names something the catalog has, in any spelling that sounds the same. "Shop", "near", "rent"
    /// and "and" name nothing, though an alias has them ("plywood shop").
    /// </summary>
    public bool Knows(string word) => namingSounds.Contains(SoundKey.Of(word));

    /// <summary>A word that names nothing and is no sign of a name either: "shop", "near", "rent", "and".</summary>
    public bool IsCommon(string word) => commonSounds.Contains(SoundKey.Of(word));

    /// <summary>
    /// A word that names nothing beside the thing it stands with, unless the two are a category's name ("cleaning
    /// products"): "products", "items".
    /// </summary>
    public static bool IsGeneral(string word) => GeneralWords.Contains(word);

    /// <summary>
    /// The catalog's word that a Latin word misspells, or null: the same first letter, and one edit away, or two for a
    /// long word (a letter added, dropped, changed, or swapped with its neighbour). The nearest wins; of equals, an
    /// English word before a Kannada one in Latin letters ("plumber", not "plumbar"), then the word in more terms, then
    /// the alphabet's first, so a query always gives the same answer.
    /// </summary>
    public string? CorrectionOf(string word)
    {
        if (word.Length < MinCorrectedLength || writtenWords.Contains(word)
            || QueryText.ScriptOf(word) != TokenScript.Latin) return null;
        var maxEdits = word.Length >= LongWordLength ? 2 : 1;
        return correctionsByFirstLetter[word[0]]
            .Where(known => Math.Abs(known.Text.Length - word.Length) <= maxEdits)
            .Select(known => (Word: known, Edits: EditsBetween(word, known.Text)))
            .Where(known => known.Edits <= maxEdits)
            .OrderBy(known => known.Edits)
            .ThenBy(known => known.Word.IsKannada)
            .ThenByDescending(known => known.Word.TermCount)
            .ThenBy(known => known.Word.Text, StringComparer.Ordinal)
            .Select(known => known.Word.Text)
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

    private static IEnumerable<CatalogTerm> TermsOf(VocabularyCategory category) =>
        category.Aliases.Select(alias => new CatalogTerm(alias.Text, IsKannada(alias.Locale)))
            .Concat(category.RentedItems.Select(item => new CatalogTerm(item.Term, IsKannada(item.Locale))))
            .Append(new CatalogTerm(category.NameEn, IsKannada: false))
            .Append(new CatalogTerm(category.NameKn ?? "", IsKannada: true));

    private static HashSet<string> SoundsOf(IEnumerable<string> terms) =>
        terms.SelectMany(WordsOf).Select(SoundKey.Of).ToHashSet(StringComparer.Ordinal);

    private static string[] WordsOf(string term) =>
        QueryText.Normalize(term).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Never a correction: "bakary", "ripeari".</summary>
    private static bool IsMisspelt(VocabularySynonym synonym) =>
        synonym.Kind is SynonymKinds.Spelling or SynonymKinds.Transliteration;

    private static bool NamesSomething(VocabularySynonym synonym) =>
        synonym.Kind is not (SynonymKinds.Filler or SynonymKinds.Rental or SynonymKinds.Shop);

    /// <summary>In Kannada letters or in Latin ones.</summary>
    private static bool IsKannada(string locale) =>
        locale is QueryVocabulary.Kannada or QueryVocabulary.KannadaInLatin;

    private readonly record struct CatalogTerm(string Text, bool IsKannada);

    private sealed record CatalogWord(string Text, int TermCount, bool IsKannada);
}
