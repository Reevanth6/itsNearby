using System.Globalization;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Reads a search's words, and never fails it (07 SR-7): when <see cref="QueryInterpreter"/> throws, the search goes on
/// with the plain words, without a place, category, brand or rental, and nothing is offered.
/// </summary>
internal sealed class QueryReader(SearchQueryOptions options, SearchMetrics metrics, ILogger<QueryReader> logger)
{
    /// <summary>What words are read by; the suggestions guess a misspelling by the same.</summary>
    public SearchQueryOptions Options => options;

    /// <summary>The interpreter. Tests make it fail.</summary>
    internal Func<string, QueryVocabulary, SearchQueryOptions, QueryPlaceChoice?, QueryInterpretation> Interpret
    {
        private get;
        init;
    } = QueryInterpreter.Interpret;

    /// <summary>The interpreter, for a second look. Tests make it fail.</summary>
    internal Func<string, QueryVocabulary, SearchQueryOptions, QueryPlaceChoice?, QueryInterpretation> InterpretAgain
    {
        private get;
        init;
    } = QueryInterpreter.InterpretAgain;

    /// <summary>The interpreter's step for the place alone. Tests make it fail.</summary>
    internal Func<string, QueryVocabulary, SearchQueryOptions, InterpretedLocation?> FindPlace
    {
        private get;
        init;
    } = QueryInterpreter.PlaceIn;

    public QueryInterpretation Read(string raw, QueryVocabulary vocabulary, QueryPlaceChoice? placeChoice = null) =>
        OrPlainWords(raw, () => Interpret(raw, vocabulary, options, placeChoice));

    /// <summary>
    /// What to search for, one after the other, when <paramref name="typed"/> finds nothing (DEC-110), each read only
    /// when it is asked for. A change that leaves no keyword, or names another place, is another search and is left
    /// out.
    /// </summary>
    public IEnumerable<QueryInterpretation> SecondReadingsOf(QueryInterpretation typed, QueryVocabulary vocabulary,
        QueryPlaceChoice? placeChoice) =>
        typed.SecondLookTexts.Select(text => SecondReadingOf(typed, text, vocabulary, placeChoice))
            .OfType<QueryInterpretation>();

    /// <summary>One of those readings; null when it is another search.</summary>
    public QueryInterpretation? SecondReadingOf(QueryInterpretation typed, string secondLookText,
        QueryVocabulary vocabulary, QueryPlaceChoice? placeChoice)
    {
        var again = ReadAgain(typed, secondLookText, vocabulary, placeChoice);
        return again.Keywords.Count > 0 && again.Location?.LocalityId == typed.Location?.LocalityId ? again : null;
    }

    /// <summary>
    /// A second look's words, read by the same rules as the typed ones. The reading still says what was typed.
    /// </summary>
    public QueryInterpretation ReadAgain(QueryInterpretation typed, string secondLookText, QueryVocabulary vocabulary,
        QueryPlaceChoice? placeChoice)
    {
        var again = OrPlainWords(secondLookText,
            () => InterpretAgain(secondLookText, vocabulary, options, placeChoice));
        return again with
        {
            Raw = typed.Raw,
            Normalized = typed.Normalized,
            SearchedFor = new SearchedWords(secondLookText, again.Normalized)
        };
    }

    private QueryInterpretation OrPlainWords(string raw, Func<QueryInterpretation> interpret)
    {
        try
        {
            return interpret();
        }
        catch (Exception exception)
        {
            metrics.RecordUnreadQuery();
            // Its type and stack only: a message may repeat what the person typed (ARC-09.1).
            logger.LogError("Reading a search's words failed with {ExceptionType}; searching them as plain keywords. "
                + "{StackTrace}", exception.GetType().FullName, exception.StackTrace);
            return PlainWordsOf(raw);
        }
    }

    /// <summary>
    /// The place a search of these words would start from; null when they name none or can't be read. A failure counts
    /// as an unread query, as in <see cref="Read"/>: it is the same interpreter that failed, so one alert covers both.
    /// </summary>
    public InterpretedLocation? PlaceIn(string raw, QueryVocabulary vocabulary)
    {
        try
        {
            return FindPlace(raw, vocabulary, options);
        }
        catch (Exception exception)
        {
            metrics.RecordUnreadQuery();
            // Its type and stack only, as above (ARC-09.1).
            logger.LogError("Reading the place in a search's words failed with {ExceptionType}; suggesting without it. "
                + "{StackTrace}", exception.GetType().FullName, exception.StackTrace);
            return null;
        }
    }

    /// <summary>
    /// Every word typed, as a keyword and nothing more. It uses none of the interpreter's parts, which may be what
    /// failed, but <see cref="PlaceFinder.IsMarker"/>: a required "near" would make every document miss.
    /// </summary>
    internal static QueryInterpretation PlainWordsOf(string raw)
    {
        var letters = string.Concat(raw.Select(character => IsWordCharacter(character) ? character : ' '));
        var words = letters.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !PlaceFinder.IsMarker(word))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return new QueryInterpretation
        {
            Raw = raw,
            Normalized = string.Join(' ', words),
            Keywords = words.Select(word => new QueryKeyword(word, [])).ToList(),
            Categories = [],
            Intent = QueryIntent.Mixed,
            IntentConfidence = 0
        };
    }

    /// <summary>A letter, a digit, or a mark: a Kannada vowel sign is part of its word.</summary>
    private static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character)
        || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark;
}
