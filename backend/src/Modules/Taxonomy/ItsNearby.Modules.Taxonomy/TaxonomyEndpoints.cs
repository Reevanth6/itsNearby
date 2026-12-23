using System.Diagnostics.CodeAnalysis;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Guest taxonomy endpoints (API-20.6, API-20.7, DEC-010). Categories, clusters and localities come from the
/// in-memory snapshot (ST-024 moved locality search there). Every 200 carries <c>Cache-Control: public</c>, so
/// browsers and the CDN reuse it for the same time (ARC-01.4).
/// </summary>
public static class TaxonomyEndpoints
{
    /// <summary>DEC-010: a search within categories or localities is 1–60 UTF-16 code units.</summary>
    public const int MaxQueryLength = 60;
    private const int MaxSearchResults = 20;

    public static void Map(IEndpointRouteBuilder app)
    {
        // Guest endpoints (ID-01.1) opt in one by one; never on the group, or every later /v1 endpoint is public.
        var group = app.MapGroup("/v1").WithTags("Taxonomy").AddEndpointFilter(AddCacheControlAsync);

        group.MapGet("/categories", ListCategoriesAsync).WithName("ListCategories").AllowAnonymous()
            .Produces<ItemsResponse<CategoryItem>>().ProducesProblem(StatusCodes.Status400BadRequest);
        group.MapGet("/categories/{id:guid}", GetCategoryAsync).WithName("GetCategory").AllowAnonymous()
            .Produces<CategoryDetail>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/categories/by-slug/{slug}", GetCategoryBySlugAsync).WithName("GetCategoryBySlug")
            .AllowAnonymous().Produces<CategoryDetail>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/category-clusters", ListClustersAsync).WithName("ListCategoryClusters").AllowAnonymous()
            .Produces<ItemsResponse<ClusterItem>>().ProducesProblem(StatusCodes.Status400BadRequest);
        group.MapGet("/localities", ListLocalitiesAsync).WithName("ListLocalities").AllowAnonymous()
            .Produces<ItemsResponse<LocalityItem>>().ProducesProblem(StatusCodes.Status400BadRequest);
        group.MapGet("/localities/by-slug/{slug}", GetLocalityBySlugAsync).WithName("GetLocalityBySlug")
            .AllowAnonymous().Produces<LocalityItem>().ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// API-20.6: the children of the request's <c>parentId</c>, the root categories of its <c>cluster</c>, or all
    /// root categories; with its <c>q</c>, a search at any depth (SCR-MC-12).
    /// </summary>
    private static async Task<IResult> ListCategoriesAsync([AsParameters] CategoryListQuery request,
        HttpContext context, TaxonomyCache cache)
    {
        var query = request.Q?.Trim() ?? "";
        if (request.ParentId.HasValue && (request.Cluster is not null || query.Length > 0))
            return Problems.ToResult(context, TaxonomyErrors.ParentWithClusterOrSearch);
        if (query.Length > MaxQueryLength) return Problems.ToResult(context, TaxonomyErrors.QueryTooLong);

        var taxonomy = await cache.GetAsync(context.RequestAborted);
        var categories = query.Length > 0 ? taxonomy.Search(query, request.Cluster, MaxSearchResults)
            : request.Cluster is not null ? taxonomy.RootsOf(request.Cluster)
            : taxonomy.ChildrenOf(request.ParentId);
        var locale = Locale(request.Lang);
        return Results.Ok(new ItemsResponse<CategoryItem>(
            categories.Select(category => ItemOf(category, taxonomy, locale)).ToList()));
    }

    /// <summary>DEC-010: a visible category with its breadcrumb, effective profile and attributes; else 404.</summary>
    private static async Task<IResult> GetCategoryAsync(Guid id, string? lang, HttpContext context,
        TaxonomyCache cache)
    {
        var taxonomy = await cache.GetAsync(context.RequestAborted);
        return taxonomy.Find(id) is { } category
            ? Results.Ok(DetailOf(category, taxonomy, Locale(lang)))
            : Problems.ToResult(context, TaxonomyErrors.CategoryNotFound);
    }

    /// <summary>ST-042: the same answer by the category's slug, for the web's category pages; else 404.</summary>
    private static async Task<IResult> GetCategoryBySlugAsync(string slug, string? lang, HttpContext context,
        TaxonomyCache cache)
    {
        var taxonomy = await cache.GetAsync(context.RequestAborted);
        return taxonomy.FindBySlug(slug) is { } category
            ? Results.Ok(DetailOf(category, taxonomy, Locale(lang)))
            : Problems.ToResult(context, TaxonomyErrors.CategoryNotFound);
    }

    /// <summary>ST-042: a locality by its slug, for the web's category × locality pages; else 404.</summary>
    private static async Task<IResult> GetLocalityBySlugAsync(string slug, string? lang, HttpContext context,
        TaxonomyCache cache)
    {
        var taxonomy = await cache.GetAsync(context.RequestAborted);
        return taxonomy.Localities.FindBySlug(slug, Locale(lang)) is { } locality
            ? Results.Ok(locality)
            : Problems.ToResult(context, TaxonomyErrors.LocalityNotFound);
    }

    private static CategoryDetail DetailOf(CategoryEntry category, TaxonomySnapshot taxonomy, string locale)
    {
        var row = category.Row;
        return new CategoryDetail(row.Id, row.Slug, NameOf(row, locale),
            Localized(locale, row.DescriptionEn, row.DescriptionKn), row.Kind, row.Cluster, row.ParentId,
            taxonomy.AncestorsOf(category).Select(ancestor => new CategoryReference(ancestor.Id,
                ancestor.Row.Slug, NameOf(ancestor.Row, locale))).ToList(),
            taxonomy.ProfileOf(category),
            taxonomy.AttributesOf(category).Select(attribute => AttributeOf(attribute, locale)).ToList());
    }

    /// <summary>
    /// DEC-010: clusters for the All-categories screen (SCR-MC-12); with <paramref name="shortcuts"/>, only the
    /// home's shortcuts in their admin-chosen order (SCR-MC-03, 08 §4 G-4, DEC-011).
    /// </summary>
    private static async Task<IResult> ListClustersAsync(string? lang, HttpContext context, TaxonomyCache cache,
        bool shortcuts = false)
    {
        var taxonomy = await cache.GetAsync(context.RequestAborted);
        var locale = Locale(lang);
        var clusters = shortcuts ? taxonomy.HomeShortcuts() : taxonomy.ClustersInUse();
        return Results.Ok(new ItemsResponse<ClusterItem>(clusters
            .Select(cluster => new ClusterItem(cluster.Code, Localized(locale, cluster.NameEn, cluster.NameKn),
                cluster.IsRestricted)).ToList()));
    }

    /// <summary>API-20.7: localities for manual location (LOC-01).</summary>
    private static async Task<IResult> ListLocalitiesAsync(string? q, string? lang, HttpContext context,
        TaxonomyCache cache)
    {
        var query = q?.Trim() ?? "";
        if (query.Length > MaxQueryLength) return Problems.ToResult(context, TaxonomyErrors.QueryTooLong);
        var taxonomy = await cache.GetAsync(context.RequestAborted);
        return Results.Ok(new ItemsResponse<LocalityItem>(
            taxonomy.Localities.Search(query, Locale(lang), MaxSearchResults)));
    }

    private static CategoryItem ItemOf(CategoryEntry category, TaxonomySnapshot taxonomy, string locale)
    {
        var row = category.Row;
        return new CategoryItem(row.Id, row.Slug, NameOf(row, locale), row.Kind, row.Cluster,
            taxonomy.HasChildren(row.Id), row.IconKey is null ? null : $"/icons/{row.IconKey}.svg",
            taxonomy.ProfileOf(category).IsClosedToBusinesses);
    }

    private static AttributeDefinitionItem AttributeOf(AttributeRow attribute, string locale) =>
        new(attribute.Key, attribute.DataType, attribute.Unit, attribute.EnumValues, attribute.IsRequired,
            attribute.IsIdentity, Localized(locale, attribute.LabelEn, attribute.LabelKn),
            EnumOptionsOf(attribute, locale));

    /// <summary>
    /// Each code with its label (DEC-062): the Kannada one when asked for and recorded, else the English one, else
    /// null. The migration's CHECK keeps one label per code, so a label is found by the code's position.
    /// </summary>
    private static IReadOnlyList<EnumOption>? EnumOptionsOf(AttributeRow attribute, string locale) =>
        attribute.EnumValues?.Select((code, position) => new EnumOption(code, Localized(locale,
            attribute.EnumLabelsEn?.ElementAtOrDefault(position),
            attribute.EnumLabelsKn?.ElementAtOrDefault(position)))).ToList();

    private static string NameOf(CategoryRow row, string locale) => Localized(locale, row.NameEn, row.NameKn);

    /// <summary>The Kannada text when Kannada is asked for and exists, else the English one (D013).</summary>
    [return: NotNullIfNotNull(nameof(english))]
    private static string? Localized(string locale, string? english, string? kannada) =>
        locale == "kn" && kannada is not null ? kannada : english;

    private static string Locale(string? lang) => lang == "kn" ? "kn" : "en";

    /// <summary>Only successful answers are cached by browsers and the CDN; errors are not.</summary>
    private static async ValueTask<object?> AddCacheControlAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        var result = await next(invocation);
        if (result is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK })
        {
            var options = invocation.HttpContext.RequestServices.GetRequiredService<TaxonomyOptions>();
            invocation.HttpContext.Response.Headers.CacheControl = $"public, max-age={options.CacheSeconds}";
        }
        return result;
    }
}

/// <summary>
/// API-20.6 query: at most one of <c>parentId</c> and <c>cluster</c>; <c>q</c> may be narrowed by cluster.
/// </summary>
public sealed record CategoryListQuery(Guid? ParentId, string? Cluster, string? Q, string? Lang);

/// <summary>Errors for the taxonomy endpoints (03 §4.2 codes).</summary>
public static class TaxonomyErrors
{
    public static readonly Error ParentWithClusterOrSearch = new(ErrorCodes.ValidationFailed,
        "parentId can't be combined with cluster or q: q searches every level, cluster narrows it.", 400);

    public static readonly Error QueryTooLong = new(ErrorCodes.ValidationFailed,
        $"q must be at most {TaxonomyEndpoints.MaxQueryLength} UTF-16 code units.", 400);

    public static readonly Error CategoryNotFound = new(ErrorCodes.NotFound, "Category not found.", 404);

    public static readonly Error LocalityNotFound = new(ErrorCodes.NotFound, "Locality not found.", 404);
}
