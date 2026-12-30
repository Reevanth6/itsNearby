namespace ItsNearby.Modules.Search;

/// <summary>
/// BUG-009, BUG-007 (DEC-110; design Docs/design/BUG-007-second-look.md §3): the words to search for when a query's own
/// find nothing, at most two tries. The first keeps everything that may be a name: misspelt words are corrected, and
/// the shop word is left out of what may be a shop's name. The second also leaves out the words the catalog doesn't
/// know. Whether a document holds a word isn't asked, and a word the catalog knows always stays, so "dog food" never
/// becomes "food".
/// </summary>
internal static class SecondLookWords
{
    /// <summary>
    /// The whole query with each try's change, its place included; empty when there is nothing to change. The
    /// <paramref name="settledWords"/> never change: an offered place's, as the visitor may still take it, and "on
    /// rent", without which the search would be another (RENT-10). With <paramref name="hasShopWordInName"/> the first
    /// try's text still holds that word: a second look leaves it out itself (<see cref="ShopWordFinder.Read"/>).
    /// </summary>
    public static IReadOnlyList<string> TextsOf(QueryScan scan, IReadOnlyList<KeywordPhrase> phrases,
        IReadOnlyList<TokenSpan> settledWords, bool hasShopWordInName)
    {
        var catalog = scan.Vocabulary.CatalogWords;
        var words = scan.Tokens.Select(token => token.Text).ToArray();
        var positions = phrases.SelectMany(phrase => phrase.Words.Indexes())
            .Where(index => !settledWords.Any(settled => settled.Contains(index))).ToList();
        var corrected = new HashSet<int>();
        foreach (var index in positions)
        {
            if (catalog.CorrectionOf(words[index]) is not { } correction) continue;
            words[index] = correction;
            corrected.Add(index);
        }

        var texts = new List<string>();
        if (corrected.Count > 0 || hasShopWordInName) texts.Add(string.Join(' ', words));
        // A shop word stays: it still says what kind of result is wanted.
        var unknown = positions.Where(index => !corrected.Contains(index) && !catalog.Knows(words[index])
            && !scan.Vocabulary.ShopWords.Contains(words[index])).ToHashSet();
        if (unknown.Count > 0 && positions.Any(index => catalog.Knows(words[index])))
            texts.Add(string.Join(' ', words.Where((_, index) => !unknown.Contains(index))));
        return texts;
    }
}
