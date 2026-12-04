namespace ItsNearby.Modules.Taxonomy;

// Public response shapes (03 §4 API-20.6/20.7, DEC-010). Explicit allowlists (ARC-02.5): never the stored rows.

public sealed record ItemsResponse<T>(IReadOnlyList<T> Items);

/// <summary>API-20.6 item, unchanged from 03.</summary>
public sealed record CategoryItem(
    Guid Id, string Slug, string Name, string Kind, string? Cluster, bool HasChildren, string? IconUrl);

/// <summary>DEC-010 `GET /v1/category-clusters` item.</summary>
public sealed record ClusterItem(string Code, string Name, bool IsRestricted);

/// <summary>The effective behaviour profile of a category after inheritance (08 §1.6, §2; DEC-010).</summary>
public sealed record CategoryProfile(
    string TypicalLocationType,
    IReadOnlyList<string> AllowedLocationTypes,
    IReadOnlyList<string> AllowedPriceTypes,
    string? RequiredCredential,
    bool IsStockTracked,
    bool IsRestricted,
    bool IsDirectoryOnly,
    bool AreReviewsEnabled,
    IReadOnlyList<string> ReviewDimensions,
    bool ArePromotionsAllowed);

/// <summary>A category in a breadcrumb.</summary>
public sealed record CategoryReference(Guid Id, string Slug, string Name);

/// <summary>An attribute an offer in this category can carry, labelled in the requested language.</summary>
public sealed record AttributeDefinitionItem(
    string Key,
    string DataType,
    string? Unit,
    IReadOnlyList<string>? EnumValues,
    bool IsRequired,
    bool IsIdentity,
    string Label);

/// <summary>
/// DEC-010 `GET /v1/categories/{id}`: the category, its breadcrumb, effective profile and attributes.
/// </summary>
public sealed record CategoryDetail(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    string Kind,
    string? Cluster,
    Guid? ParentId,
    IReadOnlyList<CategoryReference> Ancestors,
    CategoryProfile Profile,
    IReadOnlyList<AttributeDefinitionItem> Attributes);

public sealed record Coordinates(double Lat, double Lon);

/// <summary>API-20.7 item.</summary>
public sealed record LocalityItem(Guid Id, string Name, Coordinates Centroid);
