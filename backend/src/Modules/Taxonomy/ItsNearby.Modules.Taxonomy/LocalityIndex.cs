namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Locality search (API-20.7) over the gazetteer in memory (ARC-01.4, ST-024): about 1,600 localities, searched on
/// each keystroke of the location picker. The order is DEC-014's: an exact name or alias; then names that start
/// with the query; among the rest the closest spelling; then the five priority neighbourhoods (OD-02) and broader
/// kinds first ("kora" is Koramangala before the village Koralur); then spelling, the English name (lower case,
/// ordinal) and id. Immutable, so requests share it without locks.
/// <para>
/// Each API replica holds its own copy, reloaded with the taxonomy snapshot (CS-46): after a gazetteer change, for
/// up to <see cref="TaxonomyOptions.CacheSeconds"/>, and for longer while reloads fail (the last good snapshot is
/// kept), replicas may disagree, and search may disagree with reverse geocoding and the approximate area, which
/// query the database. The responses' HTTP max-age (also <c>CacheSeconds</c>) already allows the first window, but
/// not the longer one while reloads fail.
/// </para>
/// </summary>
public sealed class LocalityIndex
{
    /// <summary>
    /// The OSM place classes, broadest first (migration 0016's <c>ck_localities_kind</c>).
    /// </summary>
    private static readonly string[] KindsBroadestFirst =
        ["SUBURB", "TOWN", "QUARTER", "NEIGHBOURHOOD", "LOCALITY", "VILLAGE", "HAMLET"];

    private readonly IReadOnlyList<Entry> entries;
    private readonly IReadOnlyDictionary<string, Entry> entriesBySlug;
    private readonly double misspellingThreshold;

    /// <summary>Fails the load, not each search, when a row is inconsistent (CS-17).</summary>
    public LocalityIndex(IReadOnlyList<LocalityRow> rows, double misspellingThreshold)
    {
        this.misspellingThreshold = misspellingThreshold;
        var rowsById = rows.ToDictionary(row => row.Id);
        entries = rows.Select(row => EntryOf(row, rowsById)).ToList();
        // Slugs are citext in the table (migration 0037), so a lookup ignores case as the database would.
        entriesBySlug = entries.ToDictionary(entry => entry.Row.Slug, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The locality with <paramref name="slug"/> in any case, named in <paramref name="lang"/>; else null (ST-042).
    /// </summary>
    public LocalityItem? FindBySlug(string slug, string lang) =>
        entriesBySlug.TryGetValue(slug, out var entry) ? ItemOf(entry, lang) : null;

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
            // DEC-014 §5: the lower-case English name, ordinal, which doesn't depend on any locale, so every replica
            // agrees.
            .ThenBy(candidate => candidate.Entry.EnglishName.Normalized, StringComparer.Ordinal)
            // Guid.CompareTo compares unsigned, in display order: Postgres's uuid order.
            .ThenBy(candidate => candidate.Entry.Row.Id)
            .Take(limit)
            .Select(candidate => ItemOf(candidate.Entry, lang))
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

    private static LocalityItem ItemOf(Entry entry, string lang) =>
        new(entry.Row.Id, NameOf(entry.Row.NameEn, entry.Row.NameKn, lang),
            new Coordinates(entry.Row.Lat, entry.Row.Lon),
            entry.Area is { } area ? NameOf(area.NameEn, area.NameKn, lang) : null, entry.Row.Slug);

    private static string NameOf(string nameEn, string? nameKn, string lang) =>
        lang == "kn" && nameKn is not null ? nameKn : nameEn;

    private static Entry EntryOf(LocalityRow row, IReadOnlyDictionary<Guid, LocalityRow> rowsById) => new(
        row,
        SearchableText.Of(row.NameEn),
        new[] { row.NameEn, row.NameKn }.OfType<string>().Concat(row.Aliases).Select(TextMatch.Normalize).ToList(),
        KindRankOf(row),
        row.AreaId is { } areaId ? AreaOf(row, areaId, rowsById) : null);

    /// <summary>
    /// Throws for a kind this list lacks (one <c>ck_localities_kind</c> may gain later): <c>IndexOf</c>'s −1 would
    /// rank it as the broadest kind.
    /// </summary>
    internal static int KindRankOf(LocalityRow row)
    {
        var rank = Array.IndexOf(KindsBroadestFirst, row.Kind);
        return rank >= 0
            ? rank
            : throw new InvalidOperationException($"Locality {row.Id} has the unknown kind {row.Kind}.");
    }

    private static LocalityRow AreaOf(LocalityRow row, Guid areaId, IReadOnlyDictionary<Guid, LocalityRow> rowsById) =>
        rowsById.GetValueOrDefault(areaId)
        ?? throw new InvalidOperationException($"Locality {row.Id} is in the unknown area {areaId}.");

    /// <summary>
    /// A locality prepared once: its English name for spelling (as pg_trgm's <c>similarity(name_en, q)</c> did),
    /// every name and alias normalised for exact, prefix and contains matches, and its area (DEC-014).
    /// </summary>
    private sealed record Entry(
        LocalityRow Row, SearchableText EnglishName, IReadOnlyList<string> Names, int KindRank, LocalityRow? Area);

    private readonly record struct LocalityMatch(bool IsFound, bool IsExact, bool IsPrefix, double Spelling);
}
