using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Guest profile endpoints (ST-040): a branch (API-21.1) and a business (API-21.4). Open now and live status change
/// with time and ST-041 adds phones for signed-in readers, so answers are never cached (<c>Cache-Control:
/// no-store</c>). The global guest limiter covers them (security review ST-040 S-4).
/// </summary>
public static class ProfileEndpoints
{
    /// <summary>
    /// One answer for every id that isn't a public branch or business: unknown, unpublished, hidden, suspended,
    /// archived or not a uuid at all. Nothing tells them apart (no existence oracle).
    /// </summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such listing.", StatusCodes.Status404NotFound);

    public static void Map(IEndpointRouteBuilder app)
    {
        // Guest endpoints (ID-01.1) opt in one by one; never on the group, or every later /v1 endpoint is public.
        var branches = app.MapGroup("/v1/branches").WithTags("Profiles").AddEndpointFilter(AddNoStoreAsync);
        branches.MapGet("/{branchId}", GetBranchAsync).WithName("GetBranchProfile").AllowAnonymous()
            .Produces<PublicBranchDto>().ProducesProblem(StatusCodes.Status404NotFound);

        var businesses = app.MapGroup("/v1/businesses").WithTags("Profiles").AddEndpointFilter(AddNoStoreAsync);
        businesses.MapGet("/{businessId}", GetBusinessAsync).WithName("GetBusinessProfile").AllowAnonymous()
            .Produces<PublicBusinessDto>().ProducesProblem(StatusCodes.Status404NotFound);
    }

    // The id is an opaque path segment, so a malformed one is not found rather than invalid (design ST-040 §7).
    private static async Task<IResult> GetBranchAsync(string branchId, string? lang, HttpContext context,
        ProfileStore store, ISearchVocabularySource vocabularySource, IClock clock)
    {
        if (!Guid.TryParse(branchId, out var id)) return Problems.ToResult(context, NotFound);

        var now = clock.UtcNow;
        var rows = await store.ReadBranchAsync(id, OpeningHours.LocalDate(now), context.RequestAborted);
        if (rows is null) return Problems.ToResult(context, NotFound);

        var vocabulary = await vocabularySource.GetAsync(context.RequestAborted);
        return Results.Ok(ProfileBuilder.Branch(rows, vocabulary, Locale(lang), now));
    }

    private static async Task<IResult> GetBusinessAsync(string businessId, string? lang, HttpContext context,
        ProfileStore store, ISearchVocabularySource vocabularySource, IClock clock)
    {
        if (!Guid.TryParse(businessId, out var id)) return Problems.ToResult(context, NotFound);

        var now = clock.UtcNow;
        var rows = await store.ReadBusinessAsync(id, OpeningHours.LocalDate(now), context.RequestAborted);
        if (rows is null) return Problems.ToResult(context, NotFound);

        var vocabulary = await vocabularySource.GetAsync(context.RequestAborted);
        return Results.Ok(ProfileBuilder.Business(rows, vocabulary, Locale(lang), now));
    }

    private static string Locale(string? lang) => lang == "kn" ? "kn" : "en";

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}
