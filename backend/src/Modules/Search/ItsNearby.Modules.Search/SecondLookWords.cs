namespace ItsNearby.Modules.Search;

/// <summary>
/// BUG-009, BUG-007 (DEC-110; design Docs/design/BUG-007-second-look.md §3): the words to search for when a query's own
/// find nothing, at most two tries. The first keeps everything that may be a name: misspelt words are corrected, and
/// the shop word is left out of what may be a shop's name. The second also leaves out the words the catalog doesn't
/// know, and the general ones ("products") of a query that names no category. Whether a document holds a word isn't
/// asked, and any other word the catalog knows always stays, so "dog food" never becomes "food". Only when the
/// catalog knows none of the words are the listings asked (<see cref="QuestionOf"/>).
/// </summary>
internal static class SecondLookWords
{
    /// <summary>
    /// A query's words as read: all of them, those to search for, and the <paramref name="Settled"/> ones, which never
    /// change: an offered place's, as the visitor may still take it, and "on rent", without which the search would be
    /// another (RENT-10). In one that <paramref name="NamesCategory"/>, a general word may be part of that name:
    /// "cleaning products" never becomes "cleaning" (BUG-091).
    /// </summary>
    internal sealed record TypedWords(QueryScan Scan, IReadOnlyList<KeywordPhrase> Phrases,
        IReadOnlyList<TokenSpan> Settled, bool NamesCategory)
    {
        public bool IsGeneral(string word) => !NamesCategory && CatalogWords.IsGeneral(word);

        /// <summary>The words that may be changed or left out.</summary>
        public List<int> Positions() => Phrases.SelectMany(phrase => phrase.Words.Indexes())
            .Where(index => !Settled.Any(settled => settled.Contains(index))).ToList();
    }

    /// <summary>
    /// The whole query with each try's change, its place included; empty when there is nothing to change. With
    /// <paramref name="hasShopWordInName"/> the first try's text still holds that word: a second look leaves it out
    /// itself (<see cref="ShopWordFinder.Read"/>).
    /// </summary>
    public static IReadOnlyList<string> TextsOf(TypedWords typed, bool hasShopWordInName)
    {
        var vocabulary = typed.Scan.Vocabulary;
        var catalog = vocabulary.CatalogWords;
        var words = typed.Scan.Tokens.Select(token => token.Text).ToArray();
        var positions = typed.Positions();
        var corrected = new HashSet<int>();
        foreach (var index in positions)
        {
            // "product" is a word, though only "products" is the catalog's.
            if (typed.IsGeneral(words[index]) || catalog.CorrectionOf(words[index]) is not { } correction) continue;
            words[index] = correction;
            corrected.Add(index);
        }

        var texts = new List<string>();
        if (corrected.Count > 0 || hasShopWordInName) texts.Add(string.Join(' ', words));
        // A shop word stays: it still says what kind of result is wanted.
        var leftOut = positions.Where(index => typed.IsGeneral(words[index])
            || (!corrected.Contains(index) && !catalog.Knows(words[index])
                && !vocabulary.ShopWords.Contains(words[index]))).ToHashSet();
        if (leftOut.Count > 0 && positions.Any(index => !leftOut.Contains(index) && catalog.Knows(words[index])))
            texts.Add(string.Join(' ', words.Where((_, index) => !leftOut.Contains(index))));
        return texts;
    }

    /// <summary>
    /// What to ask the listings when the tries above find nothing (BUG-084). Null when the catalog knows one of the
    /// words that aren't general, in any spelling: it says what is wanted. Null too when leaving one out would leave
    /// none, and for a long text.
    /// </summary>
    public static ListedWordsQuestion? QuestionOf(TypedWords typed)
    {
        var vocabulary = typed.Scan.Vocabulary;
        var catalog = vocabulary.CatalogWords;
        var words = typed.Scan.Tokens.Select(token => token.Text).ToArray();
        var unknown = typed.Positions().Where(index => !vocabulary.ShopWords.Contains(words[index])).ToList();
        if (unknown.Count < 2 || unknown.Any(index => !typed.IsGeneral(words[index])
            && (catalog.Knows(words[index]) || catalog.CorrectionOf(words[index]) is not null)))
            return null;

        var asked = unknown.Select(index => words[index])
            .Where(word => ListedWordsQuestion.MayName(word) && !catalog.IsCommon(word) && !typed.IsGeneral(word))
            .Distinct(StringComparer.Ordinal).ToList();
        return asked.Count is 0 or > ListedWordsQuestion.MaxAskedWords
            ? null
            : new ListedWordsQuestion(words, unknown) { AskedWords = asked };
    }
}
