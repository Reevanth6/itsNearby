namespace ItsNearby.Modules.Search;

/// <summary>
/// A place the query names, the locale its words were in (kn-Latn for "Whitefield alli"), how many words name it and
/// every word it takes, markers included.
/// </summary>
internal sealed record PlaceInQuery(InterpretedLocation Location, string Locale, int NameWords, TokenSpan[] Words);

/// <summary>
/// 01 §3.2 step 5, SRCH-03.1: the gazetteer's localities in a query, by English or Kannada name or alias, typed in
/// either script, with the markers around them ("near Whitefield", "in HSR", "Whitefield alli", "ವೈಟ್ಫೀಲ್ಡ್ ಹತ್ತಿರ",
/// "ವೈಟ್ಫೀಲ್ಡ್ನಲ್ಲಿ"). Only the best place counts: a query has one origin.
/// </summary>
internal static class PlaceFinder
{
    private static readonly HashSet<string> MarkersBefore =
        new(StringComparer.Ordinal) { "near", "in", "at", "around" };

    /// <summary>Kannada's "in" and "near", after the name, typed in either script.</summary>
    private static readonly HashSet<string> MarkersAfter = new(StringComparer.Ordinal)
    {
        "alli", "hatra", "hattira", "hatira", "hathira", "ಹತ್ತಿರ", "ಹತ್ರ", "ಅಲ್ಲಿ", "ಬಳಿ"
    };

    /// <summary>A word that marks a place ("near", "in", "alli", "ಹತ್ತಿರ"); ST-032 drops an offered place's.</summary>
    public static bool IsMarker(string word) => MarkersBefore.Contains(word) || MarkersAfter.Contains(word);

    /// <summary>Kannada's "in" written onto the name ("ಕೋರಮಂಗಲದಲ್ಲಿ" is in Koramangala).</summary>
    private static readonly string[] KannadaLocativeSuffixes = ["ನಲ್ಲಿ", "ದಲ್ಲಿ", "ಯಲ್ಲಿ", "ವಲ್ಲಿ"];

    /// <summary>Shorter pieces ("at", "hb") are too often something else.</summary>
    private const int MinNameLength = 3;

    /// <summary>
    /// The best place in the query, found before anything else takes words: the highest confidence, then the most
    /// words ("hsr layout" over "hsr"), then the earliest. Null when no words name a locality.
    /// </summary>
    public static PlaceInQuery? FindBest(QueryScan scan) =>
        scan.FreeSpans()
            .SelectMany(span => PlacesAt(scan, span))
            .OrderByDescending(place => place.Location.Confidence)
            .ThenByDescending(place => place.NameWords)
            .FirstOrDefault();

    private static IEnumerable<PlaceInQuery> PlacesAt(QueryScan scan, TokenSpan span)
    {
        var markers = MarkersAround(scan, span);
        var isMarkedInLatinKannada = markers.Any(marker =>
            marker.Start == span.End && scan.Tokens[marker.Start].Script == TokenScript.Latin);
        foreach (var (name, hasSuffix) in NameFormsOf(scan, span).Where(form => form.Name.Length >= MinNameLength))
        {
            var matches = scan.Vocabulary.Localities.Match(
                name, scan.Options.MinSimilarity, QueryScan.MinSimilarKeyLength);
            if (matches.Count == 0) continue;
            var place = BestPlace(matches, name, PlaceFactorOf(scan, name, hasSuffix || markers.Length > 0),
                scan.Options);
            yield return place with
            {
                Locale = isMarkedInLatinKannada ? QueryVocabulary.KannadaInLatin : place.Locale,
                NameWords = span.Length,
                Words = [span, .. markers]
            };
        }
    }

    /// <summary>The words as typed, and for one Kannada word with a locative suffix, the name without it.</summary>
    private static IEnumerable<(string Name, bool HasSuffix)> NameFormsOf(QueryScan scan, TokenSpan span)
    {
        var text = scan.TextOf(span);
        yield return (text, false);
        if (span.Length != 1 || scan.Tokens[span.Start].Script != TokenScript.Kannada) yield break;
        foreach (var suffix in KannadaLocativeSuffixes.Where(suffix => text.EndsWith(suffix, StringComparison.Ordinal)))
            yield return (text[..^suffix.Length], true);
    }

    /// <summary>
    /// The marker words just before and after the name. Places are found first, so no word is taken yet.
    /// </summary>
    private static TokenSpan[] MarkersAround(QueryScan scan, TokenSpan span)
    {
        var markers = new List<TokenSpan>();
        var before = span.Start - 1;
        if (before >= 0 && MarkersBefore.Contains(scan.Tokens[before].Text)) markers.Add(new TokenSpan(before, 1));
        var after = span.End;
        if (after < scan.Tokens.Count && MarkersAfter.Contains(scan.Tokens[after].Text))
            markers.Add(new TokenSpan(after, 1));
        return [.. markers];
    }

    /// <summary>
    /// Lower for a name with no marker ("plumber whitefield") and for a name that also names a category: the words
    /// are then more likely what is searched for than where.
    /// </summary>
    private static double PlaceFactorOf(QueryScan scan, string name, bool isMarked)
    {
        var isAlsoCategory = scan.Vocabulary.Categories.MatchExactOrSound(name).Count > 0;
        return (isMarked ? 1 : scan.Options.UnmarkedPlaceFactor)
            * (isAlsoCategory ? scan.Options.PlaceAlsoCategoryFactor : 1);
    }

    /// <summary>
    /// The locality the name matches best. Localities sharing that best match are told apart as locality search
    /// does (DEC-014): a priority neighbourhood first, then the broader kind, then the English name and id; the
    /// match is then less sure (two villages called Kannalli).
    /// </summary>
    private static PlaceInQuery BestPlace(IReadOnlyList<TermMatch<LocalityTerm>> matches, string name,
        double placeFactor, SearchQueryOptions options)
    {
        var bestScore = matches.Max(match => options.MatchScore(match.Strength, match.Similarity));
        var best = matches.Where(match => options.MatchScore(match.Strength, match.Similarity) == bestScore)
            .OrderByDescending(match => match.Payload.Locality.IsPriorityNeighborhood)
            .ThenBy(match => match.Payload.Locality.BreadthRank)
            .ThenBy(match => match.Payload.Locality.NameEn, StringComparer.Ordinal)
            .ThenBy(match => match.Payload.Locality.Id)
            .ToList();
        var isAmbiguous = best.Select(match => match.Payload.Locality.Id).Distinct().Count() > 1;
        var confidence = bestScore * placeFactor * (isAmbiguous ? options.AmbiguousPlaceFactor : 1);
        var locality = best[0].Payload.Locality;
        var location = new InterpretedLocation(locality.Id, locality.NameEn, locality.NameKn, locality.Lat,
            locality.Lon, name, confidence);
        return new PlaceInQuery(location, best[0].Payload.Locale, NameWords: 0, Words: []);
    }
}
