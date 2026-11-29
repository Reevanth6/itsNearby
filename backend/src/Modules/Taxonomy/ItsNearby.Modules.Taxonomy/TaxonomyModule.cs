using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Taxonomy: categories, translations, aliases, localities (03 §3.3, OD-02/OD-03).
/// First vertical slice of the base project: API-20.6 and API-20.7 against seeded data.
/// </summary>
public sealed class TaxonomyModule : IModule
{
    public string Schema => "taxonomy";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // Guest endpoints (ID-01.1) opt in one by one; never on the group, or every later /v1 endpoint is public.
        var group = app.MapGroup("/v1").WithTags("Taxonomy");

        // API-20.6 GET /v1/categories?parentId&lang
        group.MapGet("/categories", async (Guid? parentId, string? lang, IDbConnectionFactory db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var items = await conn.QueryAsync<CategoryDto>(new CommandDefinition("""
                SELECT c.id, c.slug,
                       coalesce(t.name, en.name) AS name, c.kind, c.cluster,
                       EXISTS (SELECT 1 FROM taxonomy.categories ch WHERE ch.parent_id = c.id AND ch.is_active) AS hasChildren,
                       CASE WHEN c.icon_key IS NULL THEN NULL ELSE '/icons/' || c.icon_key || '.svg' END AS iconUrl
                FROM taxonomy.categories c
                JOIN taxonomy.category_translations en ON en.category_id = c.id AND en.locale = 'en'
                LEFT JOIN taxonomy.category_translations t ON t.category_id = c.id AND t.locale = @lang
                WHERE c.is_active AND c.parent_id IS NOT DISTINCT FROM @parentId
                ORDER BY c.sort_order, c.slug
                """, new { parentId, lang = Locale(lang) }, cancellationToken: ct));
            return Results.Ok(new { items });
        }).AllowAnonymous();

        // API-20.7 GET /v1/localities?q&lang (manual location, LOC-01)
        group.MapGet("/localities", async (string? q, string? lang, IDbConnectionFactory db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var rows = await conn.QueryAsync<LocalityRow>(new CommandDefinition("""
                SELECT l.id,
                       CASE WHEN @lang = 'kn' AND l.name_kn IS NOT NULL THEN l.name_kn ELSE l.name_en END AS name,
                       ST_Y(l.centroid::geometry) AS lat, ST_X(l.centroid::geometry) AS lon
                FROM taxonomy.localities l
                WHERE @q IS NULL OR @q = ''
                   OR l.name_en ILIKE '%' || @q || '%'
                   OR l.name_kn ILIKE '%' || @q || '%'
                   OR EXISTS (SELECT 1 FROM unnest(l.aliases) a WHERE a ILIKE '%' || @q || '%')
                   OR similarity(l.name_en, @q) > 0.3
                ORDER BY similarity(l.name_en, coalesce(@q, '')) DESC, l.name_en
                LIMIT 20
                """, new { q = q?.Trim(), lang = Locale(lang) }, cancellationToken: ct));
            return Results.Ok(new { items = rows.Select(r => new { r.Id, r.Name, centroid = new { r.Lat, r.Lon } }) });
        }).AllowAnonymous();
    }

    private static string Locale(string? lang) => lang == "kn" ? "kn" : "en";

    private sealed record CategoryDto(Guid Id, string Slug, string Name, string Kind, string? Cluster, bool HasChildren, string? IconUrl);

    private sealed record LocalityRow(Guid Id, string Name, double Lat, double Lon);
}
