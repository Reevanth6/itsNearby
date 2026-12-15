using System.Buffers;
using System.Buffers.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A public branch's profile page for the sitemap (ST-042): its id and its business's slug make the page's path
/// (DEC-041), <c>lastUpdatedAt</c> is the later of the branch's and the business's own updates, and a permanently
/// closed branch is marked so the web can leave it out after its 90 days (DEC-042). An allowlist: nothing else.
/// </summary>
public sealed record SitemapBranch(Guid Id, string Slug, DateTimeOffset LastUpdatedAt, bool IsPermanentlyClosed);

/// <summary>
/// Pages through <c>provider.v_public_branches</c> by branch id (keyset, API-01.4), so only public branches are
/// listed (03 §3.15). The cursor is the last id of the page before, in base64url: ids are public in every profile
/// path, so it hides nothing.
/// </summary>
public sealed class SitemapBranchStore(IDbConnectionFactory database)
{
    /// <summary>Architect review ST-042 §11 q2: 1 000 a page; one sitemap file holds 50 000 URLs.</summary>
    public const int PageSize = 1000;

    private const int IdBytes = 16;

    private const string PageSql = """
        SELECT branch_id AS id, slug::text AS slug,
               greatest(branch_updated_at, business_updated_at) AS lastUpdatedAt,
               operational_status = 'PERMANENTLY_CLOSED' AS isPermanentlyClosed
        FROM provider.v_public_branches
        WHERE branch_id > @afterId
        ORDER BY branch_id
        LIMIT @limit
        """;

    public async Task<Page<SitemapBranch>> ReadPageAsync(Guid afterId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = (await connection.QueryAsync<BranchRow>(new CommandDefinition(PageSql,
            new { afterId, limit = PageSize + 1 }, cancellationToken: ct))).ToList();
        var page = rows.Take(PageSize)
            .Select(row => new SitemapBranch(row.Id, row.Slug,
                new DateTimeOffset(DateTime.SpecifyKind(row.LastUpdatedAt, DateTimeKind.Utc)), row.IsPermanentlyClosed))
            .ToList();
        return new Page<SitemapBranch>(page, rows.Count > PageSize ? CursorOf(page[^1].Id) : null);
    }

    public static string CursorOf(Guid lastId) => Base64Url.EncodeToString(lastId.ToByteArray(bigEndian: true));

    /// <summary>
    /// The id a cursor names; <see cref="Guid.Empty"/> (before every id) for none; null if malformed. The status form
    /// of the decoder, because <c>TryDecodeFromChars</c> throws on a character outside base64url.
    /// </summary>
    public static Guid? AfterIdOf(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor)) return Guid.Empty;
        Span<byte> bytes = stackalloc byte[IdBytes];
        var status = Base64Url.DecodeFromChars(cursor, bytes, out _, out var written);
        return status == OperationStatus.Done && written == IdBytes
            ? new Guid(bytes, bigEndian: true)
            : null;
    }

    private sealed record BranchRow(Guid Id, string Slug, DateTime LastUpdatedAt, bool IsPermanentlyClosed);
}

/// <summary>
/// <c>GET /v1/sitemap/branches?cursor=</c> (ST-042), open to guests (ID-01.1): the same ids and slugs every profile
/// path shows, with no contact, point or address. Clients and the CDN keep a page for an hour.
/// </summary>
public static class SitemapBranchEndpoints
{
    public const int CacheSeconds = 3600;

    public static readonly Error InvalidCursor =
        new(ErrorCodes.InvalidCursor, "Unknown cursor.", StatusCodes.Status400BadRequest);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/v1/sitemap/branches", GetPageAsync).WithTags("Sitemap").WithName("GetSitemapBranches")
            .AllowAnonymous().Produces<Page<SitemapBranch>>().ProducesProblem(StatusCodes.Status400BadRequest);

    private static async Task<IResult> GetPageAsync(string? cursor, HttpContext context, SitemapBranchStore store)
    {
        if (SitemapBranchStore.AfterIdOf(cursor) is not { } afterId) return Problems.ToResult(context, InvalidCursor);

        var page = await store.ReadPageAsync(afterId, context.RequestAborted);
        context.Response.Headers.CacheControl = $"public, max-age={CacheSeconds}";
        return Results.Ok(page);
    }
}
