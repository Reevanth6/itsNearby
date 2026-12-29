namespace ItsNearby.Modules.Search;

/// <summary>
/// The keywords left once a shop word has been read. <see cref="IsPartOfName"/>: a shop word stands beside a word the
/// catalog doesn't know and that isn't a common one, so the two may be a shop's name ("Lakshmi store").
/// </summary>
internal sealed record ShopWordReading(IReadOnlyList<KeywordPhrase> Keywords, bool IsPartOfName);

/// <summary>
/// BUG-012 (DEC-110; design Docs/design/BUG-007-second-look.md §2): "electrical shop" says what is wanted, shops, and
/// what they sell. Few shops have "shop" in their documents, so it is no keyword, unless it may be part of a name.
/// Matched by exact text: "stove" and "deal" are other words.
/// </summary>
internal static class ShopWordFinder
{
    /// <summary>Whether a word that isn't the place's asks for shops, and notes the locales of those that do.</summary>
    public static bool AsksForShop(QueryScan scan)
    {
        var locales = Enumerable.Range(0, scan.Tokens.Count)
            .Where(index => !scan.IsTaken(index))
            .SelectMany(index => scan.Vocabulary.ShopWords[scan.Tokens[index].Text])
            .ToList();
        foreach (var locale in locales) scan.NoteMatchedLocale(locale);
        return locales.Count > 0;
    }

    /// <summary>
    /// The keywords without the shop words, when others remain and none of those may be a name. The
    /// <paramref name="settledWords"/>, an offered place's and a rental's, are no part of a name. A second look leaves
    /// the shop words out of a name too: the whole name found nothing.
    /// </summary>
    public static ShopWordReading Read(QueryScan scan, IReadOnlyList<KeywordPhrase> phrases,
        IReadOnlyList<TokenSpan> settledWords, bool isSecondLook)
    {
        var catalog = scan.Vocabulary.CatalogWords;
        var others = WithoutShopWords(scan, phrases);
        if (others.Count == phrases.Count || others.Count == 0) return new ShopWordReading(phrases, false);
        var isPartOfName = others.SelectMany(phrase => phrase.Words.Indexes())
            .Where(index => !settledWords.Any(words => words.Contains(index)))
            .Select(index => scan.Tokens[index].Text)
            .Any(word => !catalog.Knows(word) && !catalog.IsCommon(word));
        return new ShopWordReading(isPartOfName && !isSecondLook ? phrases : others, isPartOfName);
    }

    public static IReadOnlyList<KeywordPhrase> WithoutShopWords(QueryScan scan, IReadOnlyList<KeywordPhrase> phrases) =>
        phrases.Where(phrase => !scan.Vocabulary.ShopWords.Contains(phrase.Keyword.Text)).ToList();
}
