using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Guest profile endpoints (ST-040): a branch (API-21.1) and a business (API-21.4). Open now and live status change
/// with time, and a branch's contacts are shown to signed-in readers only (ST-041, API-21.0), so answers are never
/// cached (<c>Cache-Control: no-store</c>). The global guest limiter covers them (security review ST-040 S-4).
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
    // The caller is checked before the read, so a guest's read and a signed-in one each take one connection at a time.
    private static async Task<IResult> GetBranchAsync(string branchId, string? lang, HttpContext context,
        [AsParameters] BranchProfileServices services)
    {
        if (!Guid.TryParse(branchId, out var id)) return Problems.ToResult(context, NotFound);

        var viewer = await services.Viewers.ViewerOfAsync(context);
        var now = services.Clock.UtcNow;
        var rows = await services.Store.ReadBranchAsync(id, OpeningHours.LocalDate(now), viewer is not null,
            context.RequestAborted);
        if (rows is null) return Problems.ToResult(context, NotFound);

        services.Viewers.RecordPhonesShown(viewer,
            rows.Contacts?.Count(contact => contact.Kind != ContactKinds.Email) ?? 0);
        var vocabulary = await services.VocabularySource.GetAsync(context.RequestAborted);
        // After the profile's read, so one request holds one pooled connection at a time.
        var offers = await services.OfferCards.PreviewAsync(id, Locale(lang), context.RequestAborted);
        return Results.Ok(ProfileBuilder.Branch(rows, vocabulary, Locale(lang), now, offers));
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

    /// <summary>The answer's language: Kannada when asked for, else English (D013).</summary>
    internal static string Locale(string? lang) => lang == "kn" ? "kn" : "en";

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}

/// <summary>What the branch profile endpoint reads with (CS-12: one parameter for them).</summary>
internal sealed record BranchProfileServices(
    ProfileStore Store, ISearchVocabularySource VocabularySource, IClock Clock, ContactViewers Viewers,
    IOfferCardSource OfferCards);

/// <summary><c>provider.branch_contacts.kind</c> values: a phone and a WhatsApp number are both phones.</summary>
internal static class ContactKinds
{
    public const string Email = "EMAIL";
}
