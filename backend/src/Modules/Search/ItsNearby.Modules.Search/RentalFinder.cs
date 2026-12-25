namespace ItsNearby.Modules.Search;

/// <summary>What a query asks to rent (ST-113, RENT-09): a home, or anything else.</summary>
public sealed record RentalQuery(bool IsHome);

/// <summary>
/// What a query's rental words lead to. Without any, <see cref="Words"/> is empty. An item found sets
/// <see cref="Categories"/> and <see cref="Rental"/>; one only guessed at, <see cref="Suggestion"/>.
/// </summary>
internal sealed record RentalReading(IReadOnlyList<TokenSpan> Words)
{
    public static readonly RentalReading None = new([]);

    public IReadOnlyList<CategoryCandidate> Categories { get; init; } = [];

    public RentalQuery? Rental { get; init; }

    public CategoryCandidate? Suggestion { get; init; }
}

/// <summary>
/// ST-113 (RENT-10; design §3): "bike on rent" is a question for who rents bikes out, not who sells or repairs them.
/// One item is read, the one the rental words belong to: right after them ("rent a bike", "house rent agreement"),
/// else the nearest before them ("party chair on rent"), else the first later on ("rent royal enfield bike"). A
/// category named nearer to them, or by more words, is what is meant instead: "car driver on hire", "guest house on
/// rent".
/// </summary>
internal static class RentalFinder
{
    private sealed record ItemMatch(
        RentedItemTerm Item, TokenSpan Words, TermMatchStrength Strength, double Confidence);

    public static RentalReading Find(QueryScan scan)
    {
        var words = RentalWordsOf(scan);
        if (words.Count == 0) return RentalReading.None;
        var matches = ItemsOf(scan, words).ToList();
        var found = BestOf(matches.Where(match => match.Confidence >= scan.Options.MinConfidence), words);
        if (found.Count > 0)
        {
            if (IsCategoryMeant(scan, words, found[0].Words)) return new RentalReading(words);
            return new RentalReading(words)
            {
                Categories = found.Select(match => CandidateOf(scan, match)).ToList(),
                Rental = new RentalQuery(found[0].Item.IsHome)
            };
        }
        var guessed = BestOf(matches.Where(match => match.Confidence >= scan.Options.MinSuggestionConfidence), words);
        return new RentalReading(words)
        {
            Suggestion = guessed.Select(match => CandidateOf(scan, match)).FirstOrDefault()
        };
    }

    /// <summary>Whether a text has a rental word, for a caller that only guesses at names.</summary>
    public static bool HasRentalWord(QueryScan scan) => RentalWordsOf(scan).Count > 0;

    /// <summary>The longest at each place. By exact text only: many words sound like "rent" or "hire".</summary>
    private static List<TokenSpan> RentalWordsOf(QueryScan scan)
    {
        var words = new List<TokenSpan>();
        for (var start = 0; start < scan.Tokens.Count; start++)
        {
            var span = scan.LongestFreeSpanAt(start, candidate => scan.Vocabulary.RentalWords
                .MatchExactOrSound(scan.TextOf(candidate)).Any(match => match.Strength == TermMatchStrength.Exact));
            if (span is not { } found) continue;
            words.Add(found);
            start = found.End - 1;
        }
        return words;
    }

    private static IEnumerable<ItemMatch> ItemsOf(QueryScan scan, List<TokenSpan> rentalWords) =>
        SpansBeside(scan, rentalWords).SelectMany(span => scan.Vocabulary.RentedItems
            .Match(scan.TextOf(span), scan.Options.MinSimilarity, QueryScan.MinSimilarKeyLength)
            .Select(match => new ItemMatch(match.Payload, span, match.Strength,
                scan.Options.MatchScore(match.Strength, match.Similarity))));

    private static IEnumerable<TokenSpan> SpansBeside(QueryScan scan, List<TokenSpan> rentalWords) =>
        scan.FreeSpans().Where(span => !rentalWords.Exists(word => span.Start < word.End && word.Start < span.End));

    private static bool IsCategoryMeant(QueryScan scan, List<TokenSpan> rentalWords, TokenSpan item)
    {
        var itemPlace = PlaceOf(item, rentalWords);
        return SpansBeside(scan, rentalWords).Any(span =>
        {
            var nearer = PlaceOf(span, rentalWords).CompareTo(itemPlace);
            return (nearer < 0 || (nearer == 0 && span.Length > item.Length))
                   && scan.Vocabulary.Categories.MatchExactOrSound(scan.TextOf(span)).Count > 0;
        });
    }

    /// <summary>The matches of the item the rental words belong to, one for each category, best first.</summary>
    private static List<ItemMatch> BestOf(IEnumerable<ItemMatch> matches, List<TokenSpan> rentalWords)
    {
        var ordered = matches.OrderBy(match => PlaceOf(match.Words, rentalWords))
            .ThenByDescending(match => match.Words.Length).ThenByDescending(match => match.Confidence)
            .ThenBy(match => match.Item.Category.Id).ToList();
        return ordered.Where(match => match.Words == ordered[0].Words)
            .DistinctBy(match => match.Item.Category.Id).ToList();
    }

    /// <summary>Lower is nearer: right after a rental word, then by the words before one, then in order.</summary>
    private static (int Side, int Distance) PlaceOf(TokenSpan words, List<TokenSpan> rentalWords)
    {
        if (rentalWords.Exists(rental => rental.End == words.Start)) return (0, 0);
        var gaps = rentalWords.Where(rental => rental.Start >= words.End)
            .Select(rental => rental.Start - words.End).ToList();
        return gaps.Count > 0 ? (1, gaps.Min()) : (2, words.Start);
    }

    private static CategoryCandidate CandidateOf(QueryScan scan, ItemMatch match) =>
        new(new InterpretedCategory(match.Item.Category.Id, match.Item.Category.Kind, scan.TextOf(match.Words),
            match.Confidence), match.Words, match.Strength, match.Item.Locale);
}
