namespace ItsNearby.Modules.Taxonomy;

// The taxonomy as loaded from the database (03 §3.3, migrations 0005, 0013 and 0014). Everything public reads a
// TaxonomySnapshot built from these rows.

/// <summary>A category with its English and (optional) Kannada name and description.</summary>
public sealed record CategoryRow(
    Guid Id,
    Guid? ParentId,
    string Slug,
    string Kind,
    string? Cluster,
    int SortOrder,
    string? IconKey,
    bool IsActive,
    string NameEn,
    string? NameKn,
    string? DescriptionEn,
    string? DescriptionKn);

/// <summary>
/// An alias in its locale (en, kn, kn-Latn or mixed), including transliterations and misspellings (08 §1.4).
/// </summary>
public sealed record AliasRow(Guid CategoryId, string Alias, string Locale);

/// <summary>
/// A cluster (08 §1.1, migration 0005): the top of the hierarchy. <paramref name="HomeShortcutRank"/> (1–8) places
/// it among the home's shortcuts; null means it is not one (08 §4 G-4, DEC-011).
/// </summary>
public sealed record ClusterRow(
    string Code,
    string NameEn,
    string? NameKn,
    int SortOrder,
    bool IsActive,
    bool IsRestricted,
    int? HomeShortcutRank = null);

// ProfileRow and AttributeRow use init properties, not a positional constructor: Npgsql reports text[] columns as
// System.Array, which Dapper can't match to a string[] constructor parameter, but it can set a string[] property.

/// <summary>
/// A behaviour profile row (08 §2, DEC-010). The default row (no category) sets every field; a category's row
/// sets only what differs, and its null fields inherit.
/// </summary>
public sealed record ProfileRow
{
    public Guid? CategoryId { get; init; }
    public string? TypicalLocationType { get; init; }
    public string[]? AllowedLocationTypes { get; init; }
    public string[]? AllowedPriceTypes { get; init; }
    public string? RequiredCredential { get; init; }
    public bool? IsStockTracked { get; init; }
    public bool? IsRestricted { get; init; }
    public bool? IsDirectoryOnly { get; init; }
    public bool? AreReviewsEnabled { get; init; }
    public string[]? ReviewDimensions { get; init; }
    public bool? ArePromotionsAllowed { get; init; }

    /// <summary>08 G-3, owner Q9 (migration 0056): whether SERVICE offers may list class batches.</summary>
    public bool? AreBatchesAllowed { get; init; }

    /// <summary>ST-064 (migration 0069): no business can enter the category yet.</summary>
    public bool? IsClosedToBusinesses { get; init; }
}

/// <summary>An attribute a category's offers can carry (03 §3.3 attribute_definitions).</summary>
public sealed record AttributeRow
{
    public Guid CategoryId { get; init; }
    public required string Key { get; init; }
    public required string DataType { get; init; }
    public string? Unit { get; init; }
    public string[]? EnumValues { get; init; }

    /// <summary>
    /// DEC-062 (migration 0065): one label per code, in the codes' order; null when none is recorded.
    /// </summary>
    public string[]? EnumLabelsEn { get; init; }
    public string[]? EnumLabelsKn { get; init; }
    public bool IsRequired { get; init; }
    public bool IsIdentity { get; init; }
    public required string LabelEn { get; init; }
    public string? LabelKn { get; init; }
}

/// <summary>A gazetteer locality (LOC-01.5; migrations 0003, 0016): what locality search needs.</summary>
public sealed record LocalityRow
{
    public Guid Id { get; init; }
    public required string NameEn { get; init; }
    public string? NameKn { get; init; }

    /// <summary>URL key of the category × locality pages (migration 0043, ST-042).</summary>
    public required string Slug { get; init; }

    public string[] Aliases { get; init; } = [];
    public double Lat { get; init; }
    public double Lon { get; init; }

    /// <summary>The suburb or town it is in or near, which tells same-named localities apart (DEC-014).</summary>
    public Guid? AreaId { get; init; }

    public required string Kind { get; init; }
    public bool IsPriorityNeighborhood { get; init; }
}

/// <summary>An active search synonym (03 §3.3, 01 §3.2 steps 5a, 5b and 6; ST-031).</summary>
public sealed record SynonymRow
{
    public required string Locale { get; init; }
    public required string TermNormalized { get; init; }
    public string[] ExpandsTo { get; init; } = [];
    public required string Kind { get; init; }
}

/// <summary>
/// A freshness window (03 §3.3): for one field of a category's offers, or of every category when
/// <paramref name="CategoryId"/> is null (the platform default, migration 0004).
/// </summary>
public sealed record FreshnessRow(Guid? CategoryId, string Field, TimeSpan FreshFor);

/// <summary>What people ask to rent from a category (ST-113, 03 §3.3).</summary>
public sealed record RentedItemRow(Guid CategoryId, string Locale, string TermNormalized, bool IsHome);

public sealed record TaxonomyRows(
    IReadOnlyList<CategoryRow> Categories,
    IReadOnlyList<AliasRow> Aliases,
    IReadOnlyList<ClusterRow> Clusters,
    IReadOnlyList<ProfileRow> Profiles,
    IReadOnlyList<AttributeRow> Attributes,
    IReadOnlyList<LocalityRow> Localities,
    IReadOnlyList<SynonymRow> Synonyms,
    IReadOnlyList<FreshnessRow> FreshnessPolicies)
{
    public IReadOnlyList<RentedItemRow> RentedItems { get; init; } = [];
}
