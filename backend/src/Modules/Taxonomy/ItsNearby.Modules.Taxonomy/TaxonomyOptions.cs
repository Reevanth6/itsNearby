namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Taxonomy caching and search within categories and localities (DEC-010, ST-024). The values are provisional
/// build defaults, so they live in config ("Taxonomy") and are checked at startup.
/// </summary>
public sealed class TaxonomyOptions
{
    public const string Section = "Taxonomy";

    /// <summary>
    /// ARC-01.4: how long the in-memory taxonomy snapshot is served before a reload, and the HTTP max-age.
    /// </summary>
    public int CacheSeconds { get; set; } = 300;

    /// <summary>
    /// After a failed reload the previous snapshot is served for this long before the next try, so a database
    /// blip neither breaks browsing nor sends every request to a struggling database.
    /// </summary>
    public int ReloadRetrySeconds { get; set; } = 30;

    /// <summary>
    /// DEC-025 item 2: how long a reload may take, its wait for a database connection included, before it counts as
    /// failed. One request reloads for all (a search, say) and waits for it. The first load has no such limit, as there
    /// is no previous snapshot to serve.
    /// </summary>
    public int ReloadTimeoutMs { get; set; } = 2000;

    /// <summary>
    /// Trigram similarity (0–1] from which a misspelt search still matches ("barathnatyam", 08 §1.4;
    /// "koramangla"). 0.3 is pg_trgm's default. Category and locality search both compute it in memory
    /// (TextMatch).
    /// </summary>
    public double MisspellingThreshold { get; set; } = 0.3;

    /// <summary>Fails at startup, not on the first request, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (CacheSeconds <= 0)
            throw new InvalidOperationException($"{Section}:{nameof(CacheSeconds)} must be positive.");
        if (ReloadRetrySeconds <= 0)
            throw new InvalidOperationException($"{Section}:{nameof(ReloadRetrySeconds)} must be positive.");
        if (ReloadTimeoutMs <= 0)
            throw new InvalidOperationException($"{Section}:{nameof(ReloadTimeoutMs)} must be positive.");
        if (MisspellingThreshold is <= 0 or > 1)
            throw new InvalidOperationException(
                $"{Section}:{nameof(MisspellingThreshold)} must be above 0 and at most 1.");
    }
}
