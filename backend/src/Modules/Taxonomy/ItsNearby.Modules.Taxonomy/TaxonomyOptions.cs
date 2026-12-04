namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Taxonomy caching and search within categories (DEC-010). Both values are provisional build defaults, so they
/// live in config ("Taxonomy") and are checked at startup.
/// </summary>
public sealed class TaxonomyOptions
{
    public const string Section = "Taxonomy";

    /// <summary>
    /// ARC-01.4: how long the in-memory taxonomy snapshot is served before a reload, and the HTTP max-age.
    /// </summary>
    public int CacheSeconds { get; set; } = 300;

    /// <summary>
    /// Trigram similarity (0–1] from which a misspelt search still finds a category ("barathnatyam", 08 §1.4).
    /// 0.3 is pg_trgm's default.
    /// </summary>
    public double MisspellingThreshold { get; set; } = 0.3;

    /// <summary>Fails at startup, not on the first request, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (CacheSeconds <= 0)
            throw new InvalidOperationException($"{Section}:{nameof(CacheSeconds)} must be positive.");
        if (MisspellingThreshold is <= 0 or > 1)
            throw new InvalidOperationException(
                $"{Section}:{nameof(MisspellingThreshold)} must be above 0 and at most 1.");
    }
}
