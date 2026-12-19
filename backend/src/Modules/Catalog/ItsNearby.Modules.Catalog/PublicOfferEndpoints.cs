using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// The guest offer reads (ST-060 design §12): a public branch's offers (API-21.2) and one offer (API-21.3). The global
/// guest limiter covers them (S-10: no separate bucket); freshness is computed at read time, so answers aren't cached
/// (<c>Cache-Control: no-store</c>, as API-21.1). They take no <c>lat</c>/<c>lon</c> and return no distance (S-8).
/// </summary>
public static class PublicOfferEndpoints
{
    public const int DefaultPageSize = 20;

    /// <summary>S-10: at most 50 a page; no bulk, export or "updated since" parameter.</summary>
    public const int MaxPageSize = 50;

    public static readonly Error LimitOutOfRange = new(ErrorCodes.ValidationFailed,
        $"limit must be from 1 to {MaxPageSize}.", StatusCodes.Status400BadRequest);

    public static void Map(IEndpointRouteBuilder app)
    {
        // Guest endpoints (ID-01.1) opt in one by one; never on the group.
        var group = app.MapGroup("/v1").WithTags("Offers").AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(invocation);
        });
        group.MapGet("/branches/{branchId}/offers", ListAsync).WithName("ListBranchOffers").AllowAnonymous()
            .Produces<Page<OfferCard>>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/offers/{offerId}", GetAsync).WithName("GetOffer").AllowAnonymous()
            .Produces<OfferDetailDto>().ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>"kn" for Kannada, English for anything else (as API-21.1).</summary>
    public static string Locale(string? lang) => lang == PublicOfferCards.Kannada ? PublicOfferCards.Kannada : "en";

    // An id is an opaque path segment, so a malformed one is not found (as API-21.1): nothing tells an unknown, a
    // hidden and a malformed id apart.
    private static async Task<IResult> ListAsync(string branchId, string? lang, string? cursor, int? limit,
        HttpContext context, PublicOfferCards cards, PublicOfferStore store)
    {
        if (!Guid.TryParse(branchId, out var id)) return Problems.ToResult(context, CatalogErrors.NotFound);
        if (limit is < 1 or > MaxPageSize) return Problems.ToResult(context, LimitOutOfRange);
        PublicOfferPosition? after = null;
        if (cursor is not null && (after = PublicOfferCursor.Read(cursor)) is null)
            return Problems.ToResult(context, CatalogErrors.InvalidCursor);
        if (!await store.IsPublicBranchAsync(id, context.RequestAborted))
            return Problems.ToResult(context, CatalogErrors.NotFound);

        var (page, next) = await cards.PageAsync(id, Locale(lang), after, limit ?? DefaultPageSize,
            context.RequestAborted);
        return Results.Ok(new Page<OfferCard>(page, next is null ? null : PublicOfferCursor.Write(next)));
    }

    private static async Task<IResult> GetAsync(string offerId, string? lang, HttpContext context,
        PublicOfferCards cards)
    {
        if (!Guid.TryParse(offerId, out var id)) return Problems.ToResult(context, CatalogErrors.NotFound);
        var detail = await cards.DetailAsync(id, Locale(lang), context.RequestAborted);
        return detail is null ? Problems.ToResult(context, CatalogErrors.NotFound) : Results.Ok(detail);
    }
}

/// <summary>
/// API-21.2's cursor: the last card's title and id as base64url JSON. Unsigned, like the sitemap's: both are in the
/// answer already, so a made-up cursor only starts a page elsewhere in the same public list.
/// </summary>
public static class PublicOfferCursor
{
    /// <summary>
    /// A position's title is at most <see cref="PublicOfferStore.MaxSortTitleChars"/> characters; the web JSON
    /// escapes each non-ASCII one, taking up to 12 bytes for one outside the BMP (two <c>\uXXXX</c>), and the id
    /// and the property names take at most 64 more.
    /// </summary>
    private const int MaxCursorBytes = PublicOfferStore.MaxSortTitleChars * 12 + 64;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Write(PublicOfferPosition position) =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(position, Json));

    /// <summary>Null for anything that isn't a cursor this endpoint wrote.</summary>
    public static PublicOfferPosition? Read(string cursor)
    {
        if (cursor.Length > Base64Url.GetEncodedLength(MaxCursorBytes)) return null;
        var bytes = new byte[Base64Url.GetMaxDecodedLength(cursor.Length)];
        // The status form: the Try form throws on some malformed input instead of answering false.
        if (Base64Url.DecodeFromChars(cursor, bytes, out _, out var written) != OperationStatus.Done) return null;
        try
        {
            var position = JsonSerializer.Deserialize<PublicOfferPosition>(bytes.AsSpan(0, written), Json);
            return position is { Title: { } title } && position.Id != Guid.Empty && IsTitleWritten(title)
                ? position
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Security code review C-17: a title this endpoint writes has at most
    /// <see cref="PublicOfferStore.MaxSortTitleChars"/> characters, counted by code point as <c>left()</c> counts
    /// them, and no NUL, which Postgres refuses in <c>text</c> (a 500, not a 400). The JSON reader has already
    /// refused a lone surrogate and bytes that aren't UTF-8 (<c>PublicOfferApiTests</c>), so the text is well formed.
    /// </summary>
    private static bool IsTitleWritten(string title)
    {
        var characters = 0;
        foreach (var character in title.EnumerateRunes())
        {
            if (character.Value == 0 || ++characters > PublicOfferStore.MaxSortTitleChars) return false;
        }
        return true;
    }
}
