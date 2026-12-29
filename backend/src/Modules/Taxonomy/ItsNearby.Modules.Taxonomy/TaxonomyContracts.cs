namespace ItsNearby.Modules.Taxonomy;

// Public response shapes (03 §4 API-20.6/20.7, DEC-010). Explicit allowlists (ARC-02.5): never the stored rows.

public sealed record ItemsResponse<T>(IReadOnlyList<T> Items);

/// <summary>
/// API-20.6 item. <c>IsClosedToBusinesses</c> (ST-064, additive) lets a shop's category picker say that this kind of
/// business can't be listed yet; customers browse it all the same.
/// </summary>
public sealed record CategoryItem(Guid Id, string Slug, string Name, string Kind, string? Cluster, bool HasChildren,
    string? IconUrl, bool IsClosedToBusinesses);

/// <summary>DEC-010 `GET /v1/category-clusters` item.</summary>
public sealed record ClusterItem(string Code, string Name, bool IsRestricted);

/// <summary>
/// The effective behaviour profile of a category after inheritance (08 §1.6, §2; DEC-010). <c>AreBatchesAllowed</c>
/// (ST-060, 08 G-3, additive) tells the offer editor whether a service may list class batches.
/// </summary>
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
    bool ArePromotionsAllowed,
    bool AreBatchesAllowed,
    bool IsClosedToBusinesses);

/// <summary>A category in a breadcrumb.</summary>
public sealed record CategoryReference(Guid Id, string Slug, string Name);

/// <summary>
/// An attribute an offer in this category can carry, labelled in the requested language. <see cref="EnumOptions"/>
/// is <see cref="EnumValues"/> with their labels (DEC-062), null when the attribute has no codes.
/// </summary>
public sealed record AttributeDefinitionItem(
    string Key,
    string DataType,
    string? Unit,
    IReadOnlyList<string>? EnumValues,
    bool IsRequired,
    bool IsIdentity,
    string Label,
    IReadOnlyList<EnumOption>? EnumOptions);

/// <summary>An ENUM attribute's code and its label in the requested language; null when none is recorded.</summary>
public sealed record EnumOption(string Value, string? Label);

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

/// <summary>
/// API-20.7 item. <c>Area</c> (DEC-014, additive) is the suburb or town the locality is in or near, so a picker can
/// tell same-named localities apart. It is null for a suburb or town, or when the name already says it.
/// <c>Slug</c> (ST-042, additive) is the locality's key in the web's category × locality URLs.
/// </summary>
public sealed record LocalityItem(Guid Id, string Name, Coordinates Centroid, string? Area, string Slug);

/// <summary>
/// API-20.8 answer; the point is not echoed (03 §4.7). <c>IsInServiceRegion</c> (DEC-014, additive) says whether the
/// point is inside the Bengaluru service region. Outside it there is no locality, and clients show "itsNearby
/// currently covers Bengaluru" (LOC-01.6) with <c>NearestServedArea</c>, when there is one (ST-119 slice 5, additive).
/// </summary>
public sealed record ReverseGeocodeResponse(Guid? LocalityId, string? LocalityName, bool IsInServiceRegion,
    NearestServedArea? NearestServedArea);

/// <summary>
/// The suburb or town of the service region nearest to a point outside it, and about how far away it is, in whole
/// kilometres (LOC-01.6). A client can search from it as from any locality the visitor picks.
/// </summary>
public sealed record NearestServedArea(LocalityItem Locality, int DistanceKm);

/// <summary>
/// LOC-01.7 approximate area (DEC-014): the suburb or town nearest the request's IP location, or null when it is
/// unknown or outside Bengaluru (clients then use the Bengaluru centre, LOC-01.3). Clients show
/// <c>Attribution</c> with the area whenever it is set: the IP database's licence asks for it.
/// </summary>
public sealed record ApproximateAreaResponse(LocalityItem? Locality, string? Attribution);
