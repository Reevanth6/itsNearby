namespace ItsNearby.Modules.Taxonomy.Contracts;

/// <summary>Public contract of the Taxonomy module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class TaxonomyEvents
{
    public const string Module = "Taxonomy";

    /// <summary>
    /// EVT-14: categories were created, renamed, given aliases or deactivated (03 §5, API-90.10). Search reindexes
    /// the documents in them.
    /// </summary>
    public const string TaxonomyChanged = "TaxonomyChanged";
}

/// <summary>EVT-14 payload (03 §5: categoryIds[], changeKind CREATED, UPDATED, ALIASES or DEACTIVATED).</summary>
public sealed record TaxonomyChangedPayload(IReadOnlyList<Guid> CategoryIds, string ChangeKind);
