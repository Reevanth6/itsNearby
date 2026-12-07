namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Locality search (API-20.7) over the gazetteer in memory (ARC-01.4, ST-024): about 1,600 localities, searched on
/// each keystroke of the location picker. The order is DEC-014's: an exact name or alias; then names that start
/// with the query; among the rest the closest spelling; then the five priority neighbourhoods (OD-02) and broader
/// kinds first ("kora" is Koramangala before the village Koralur); then spelling, name and id. Immutable, so
/// requests share it without locks.
/// </summary>
public sealed class LocalityIndex
{
    /// <summary>
    /// The OSM place classes, broadest first (migration 0016's <c>ck_localities_kind</c>).
    /// </summary>
    private static readonly string[] KindsBroadestFirst =
        ["SUBURB", "TOWN", "QUARTER", "NEIGHBOURHOOD", "LOCALITY", "VILLAGE", "HAMLET"];

    private readonly IReadOnlyList<Entry> entries;
    private readonly Dictionary<Guid, LocalityRow> rowsById;
    private readonly double misspellingThreshold;

    public LocalityIndex(IReadOnlyList<LocalityRow> rows, double misspellingThreshold)
    {
        this.misspellingThreshold = misspellingThreshold;
        rowsById = rows.ToDictionary(row => row.Id);
        entries = rows.Select(EntryOf).ToList();
    }

    /// <summary>
    /// Up to <paramref name="limit"/> localities matching <paramref name="query"/>, named in
    /// <paramref name="lang"/> where the gazetteer has it; an empty query lists the first ones in the same order.
    /// </summary>
    public IReadOnlyList<LocalityItem> Search(string query, string lang, int limit)
    {
        var searched = SearchableText.Of(query);
        return entries
            .Select(entry => (Entry: entry, Match: MatchOf(searched, entry)))
            .Where(candidate => candidate.Match.IsFound)
            .OrderByDescending(candidate => candidate.Match.IsExact)
            .ThenByDescending(candidate => candidate.Match.IsPrefix)
            .ThenByDescending(candidate => candidate.Match.IsPrefix ? 0 : candidate.Match.Spelling)
            .ThenByDescending(candidate => candidate.Entry.Row.IsPriorityNeighborhood)
            .ThenBy(candidate => candidate.Entry.KindRank)
            .ThenByDescending(candidate => candidate.Match.Spelling)
            .ThenBy(candidate => candidate.Entry.Row.NameEn, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Entry.IdText, StringComparer.Ordinal)
            .Take(limit)
            .Select(candidate => ItemOf(candidate.Entry.Row, lang))
            .ToList();
    }

    private LocalityMatch MatchOf(SearchableText query, Entry entry)
    {
        var spelling = TextMatch.Similarity(query.Trigrams, entry.EnglishName.Trigrams);
        var isExact = entry.Names.Any(name => name == query.Normalized);
        var isPrefix = entry.Names.Any(name => name.StartsWith(query.Normalized, StringComparison.Ordinal));
        var isFound = isPrefix || spelling >= misspellingThreshold
            || entry.Names.Any(name => name.Contains(query.Normalized, StringComparison.Ordinal));
        return new LocalityMatch(isFound, isExact, isPrefix, spelling);
    }

    private LocalityItem ItemOf(LocalityRow row, string lang) =>
        new(row.Id, NameOf(row.NameEn, row.NameKn, lang), new Coordinates(row.Lat, row.Lon),
            // fk_localities_area: an area is always a loaded locality.
            row.AreaId is { } areaId ? NameOf(rowsById[areaId].NameEn, rowsById[areaId].NameKn, lang) : null);

    private static string NameOf(string nameEn, string? nameKn, string lang) =>
        lang == "kn" && nameKn is not null ? nameKn : nameEn;

    private static Entry EntryOf(LocalityRow row) => new(
        row,
        SearchableText.Of(row.NameEn),
        new[] { row.NameEn, row.NameKn }.OfType<string>().Concat(row.Aliases).Select(TextMatch.Normalize).ToList(),
        Array.IndexOf(KindsBroadestFirst, row.Kind),
        // Postgres orders uuids byte by byte, which is the order of their lower-case text.
        row.Id.ToString("D"));

    /// <summary>
    /// A locality prepared once: its English name for spelling (as pg_trgm's <c>similarity(name_en, q)</c> did),
    /// and every name and alias normalised for exact, prefix and contains matches.
    /// </summary>
    private sealed record Entry(
        LocalityRow Row, SearchableText EnglishName, IReadOnlyList<string> Names, int KindRank, string IdText);

    private readonly record struct LocalityMatch(bool IsFound, bool IsExact, bool IsPrefix, double Spelling);
}
