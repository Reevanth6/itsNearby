using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// 07 SR-4, ST-060 design §23.14 item 4 (designed with search-relevance): the <c>brand|model|</c> keys of a query's
/// exact-model path. Only with a brand a BRAND synonym names; the model is a window of up to three adjacent model
/// words with a digit in it ("hs 1200", "hs-1200" and "hs1200" are all <c>hs1200</c>). Brand-major: every window of
/// the brand's name, then of the words typed for it when they compact otherwise ("havels"), at most
/// <see cref="SearchQueryOptions.MaxModelKeys"/>.
/// </summary>
internal static class ModelFinder
{
    private const int MaxModelWords = 3;

    /// <summary>
    /// A bare number this short is a model word only after a Latin one ("note 13"; "2 fans" is a count).
    /// </summary>
    private const int MaxDigitsOfTrailingNumber = 2;

    // The windows' order: a word with letters and digits, or a word and the number after it ("hs 1200"), first;
    // three words; a number and the word after it; a bare number last, and only when nothing better is in its run.
    private const int LettersAndDigits = 0;
    private const int ThreeWords = 1;
    private const int NumberThenWord = 2;
    private const int BareNumber = 3;

    public static IReadOnlyList<string> KeysOf(QueryScan scan, IReadOnlyList<KeywordPhrase> phrases,
        IReadOnlyList<TokenSpan> offeredPlaceWords)
    {
        var brandPhrase = phrases.FirstOrDefault(phrase => phrase.Brand is not null);
        if (brandPhrase?.Brand is not { } brand) return [];
        var windows = WindowsOf(scan, ModelWordsOf(scan, offeredPlaceWords));
        return new[] { brand.Name, brand.MatchedText }
            .SelectMany(brandForm => windows.Select(window => ItemIdentity.ModelPrefixOf(brandForm, window)))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(scan.Options.MaxModelKeys)
            .ToList();
    }

    /// <summary>
    /// A model word is free (not the place or a filler), outside an offered place and every vocabulary term (the
    /// brand itself, "fan", "sector 2"), of Latin letters, digits or both, and not a measure ("9w", "1.5ton").
    /// </summary>
    private static bool[] ModelWordsOf(QueryScan scan, IReadOnlyList<TokenSpan> offeredPlaceWords)
    {
        var tokens = scan.Tokens;
        var isVocabulary = VocabularyWordsOf(scan);
        var isModelWord = new bool[tokens.Count];
        for (var index = 0; index < tokens.Count; index++)
        {
            var word = new TokenSpan(index, 1);
            isModelWord[index] = !scan.IsTaken(index) && !isVocabulary[index] && !offeredPlaceWords.Any(word.IsInside)
                && IsModelLike(tokens, index, isModelWord);
        }
        return isModelWord;
    }

    private static bool IsModelLike(IReadOnlyList<QueryToken> tokens, int index, bool[] isModelWord)
    {
        var token = tokens[index];
        return token.Script switch
        {
            TokenScript.Latin => true,
            TokenScript.Alphanumeric => !QueryText.IsMeasure(token.Text),
            TokenScript.Number => token.Text.Count(char.IsAsciiDigit) > MaxDigitsOfTrailingNumber
                || (index > 0 && isModelWord[index - 1] && tokens[index - 1].Script == TokenScript.Latin),
            _ => false
        };
    }

    /// <summary>
    /// The words of every free run that names a synonym, brand, category or locality, exactly or by sound.
    /// </summary>
    private static bool[] VocabularyWordsOf(QueryScan scan)
    {
        var vocabulary = scan.Vocabulary;
        var isVocabulary = new bool[scan.Tokens.Count];
        foreach (var span in scan.FreeSpans())
        {
            var text = scan.TextOf(span);
            if (vocabulary.Expansions.MatchExactOrSound(text).Count == 0
                && vocabulary.Categories.MatchExactOrSound(text).Count == 0
                && vocabulary.Localities.MatchExactOrSound(text).Count == 0) continue;
            for (var index = span.Start; index < span.End; index++) isVocabulary[index] = true;
        }
        return isVocabulary;
    }

    /// <summary>Every run's windows, in the order above, leftmost first within each.</summary>
    private static IReadOnlyList<string> WindowsOf(QueryScan scan, bool[] isModelWord) =>
        RunsOf(isModelWord)
            .SelectMany(run => WindowsOfRun(scan.Tokens, run))
            .OrderBy(window => window.Order)
            .ThenBy(window => window.Words.Start)
            .Select(window => scan.TextOf(window.Words))
            .ToList();

    private static IEnumerable<TokenSpan> RunsOf(bool[] isModelWord)
    {
        var start = 0;
        while (start < isModelWord.Length)
        {
            if (!isModelWord[start])
            {
                start++;
                continue;
            }
            var end = start;
            while (end < isModelWord.Length && isModelWord[end]) end++;
            yield return new TokenSpan(start, end - start);
            start = end;
        }
    }

    private static IEnumerable<(TokenSpan Words, int Order)> WindowsOfRun(IReadOnlyList<QueryToken> tokens,
        TokenSpan run)
    {
        var windows = new List<(TokenSpan Words, int Order)>();
        for (var start = run.Start; start < run.End; start++)
        {
            for (var length = 1; length <= MaxModelWords && start + length <= run.End; length++)
            {
                var words = new TokenSpan(start, length);
                if (OrderOf(tokens, words) is { } order) windows.Add((words, order));
            }
        }
        var hasLettersAndDigits = windows.Any(window => window.Order == LettersAndDigits);
        return windows.Where(window => window.Order != BareNumber || !hasLettersAndDigits);
    }

    private static int? OrderOf(IReadOnlyList<QueryToken> tokens, TokenSpan words)
    {
        var scripts = Enumerable.Range(words.Start, words.Length).Select(index => tokens[index].Script).ToList();
        return scripts switch
        {
            [TokenScript.Alphanumeric] => LettersAndDigits,
            [TokenScript.Number] => BareNumber,
            [TokenScript.Latin, var second] when HasDigits(second) => LettersAndDigits,
            [var first, TokenScript.Latin] when HasDigits(first) => NumberThenWord,
            [_, _, _] when scripts.Any(HasDigits) => ThreeWords,
            _ => null
        };
    }

    private static bool HasDigits(TokenScript script) => script is TokenScript.Number or TokenScript.Alphanumeric;
}
