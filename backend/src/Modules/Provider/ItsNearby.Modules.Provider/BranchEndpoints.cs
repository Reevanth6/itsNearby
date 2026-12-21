using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The branch endpoints of ST-051 (API-40.6, API-40.6a, API-40.7, API-40.8, API-40.9, API-40.13, API-40.14) and
/// ST-053's public preview. The fallback policy requires a signed-in user with current consents; the services then
/// check the business or branch (API-04.2). The answers hold a private address for those who may see it, so none is
/// stored by a browser or proxy.
/// </summary>
public static class BranchEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var branches = app.MapGroup("/v1/provider/branches").WithTags("Provider")
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });

        branches.MapPost("", CreateAsync).WithName("CreateBranch").RequireIdempotencyKey(WithoutPrivateAddress)
            .Produces<ProviderBranchDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        branches.MapGet("/{branchId:guid}", async (Guid branchId, HttpContext context, BranchService service,
                ISearchVocabularySource vocabulary) =>
                Respond(context, await Named(service.GetAsync(Caller(context), branchId, context.RequestAborted),
                        vocabulary, context.RequestAborted),
                    branch => WithVersion(context, branch, Results.Ok(branch))))
            .WithName("GetMyBranch").Produces<ProviderBranchDto>().ProducesProblem(StatusCodes.Status404NotFound);

        // ST-053 design §14, security review ST-053 S-4: what customers would see, draft or published.
        branches.MapGet("/{branchId:guid}/public-preview", async (Guid branchId, string? lang, HttpContext context,
                BranchPreviewService preview) =>
                Respond(context, await preview.PreviewAsync(Caller(context), branchId, ProfileEndpoints.Locale(lang),
                    context.RequestAborted), Results.Ok))
            .WithName("PreviewMyBranch").Produces<PublicBranchDto>().ProducesProblem(StatusCodes.Status404NotFound);

        branches.MapPatch("/{branchId:guid}", UpdateAsync).WithName("UpdateMyBranch")
            .Produces<ProviderBranchDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        branches.MapPut("/{branchId:guid}/service-areas", SetServiceAreasAsync).WithName("SetMyBranchServiceAreas")
            .Produces<BranchServiceAreasDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        branches.MapPut("/{branchId:guid}/contacts", SetContactsAsync).WithName("SetMyBranchContacts")
            .Produces<BranchContactsDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        MapPublication(branches);

        // API-40.6a (design §14): the answer is where an owner's address is, so no browser or proxy keeps it.
        app.MapPost("/v1/provider/geo/geocode-address", async (GeocodeAddressRequest request, HttpContext context,
                AddressLookup lookup) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Respond(context, await lookup.GeocodeAsync(Caller(context), request, context.RequestAborted),
                    Results.Ok);
            })
            .WithTags("Provider").WithName("GeocodeAddress").Produces<GeocodedAddressDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> CreateAsync(CreateBranchRequest request, HttpContext context,
        BranchService service, ISearchVocabularySource vocabulary) =>
        Respond(context,
            await NamedAfterTheWrite(service.CreateAsync(Caller(context), request, context.RequestAborted), vocabulary,
                context),
            branch => WithVersion(context, branch, Results.Created($"/v1/provider/branches/{branch.Id}", branch)));

    // API-01.3: a PATCH of a versioned resource names the version read, as If-Match; without one it is 428.
    private static async Task<IResult> UpdateAsync(Guid branchId, UpdateBranchRequest request, HttpContext context,
        BranchService service, ISearchVocabularySource vocabulary)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new BranchUpdate(Caller(context), branchId, version, request);
        return Respond(context,
            await NamedAfterTheWrite(service.UpdateAsync(update, context.RequestAborted), vocabulary, context),
            branch => WithVersion(context, branch, Results.Ok(branch)));
    }

    // API-40.8, design §15.1: the whole set, at the branch version the caller read.
    private static async Task<IResult> SetServiceAreasAsync(Guid branchId, SetServiceAreasRequest request,
        HttpContext context, ServiceAreaService service, ISearchVocabularySource vocabulary)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new ServiceAreaUpdate(new BranchVersionedWrite(Caller(context), branchId, version), request);
        var answer = await service.SetAsync(update, context.RequestAborted);
        if (answer.IsSuccess && await VocabularyAfterTheWriteAsync(vocabulary, context) is { } names)
            answer = Result<BranchServiceAreasDto>.Ok(BranchLocalityNames.Named(answer.Value, names));
        return Respond(context, answer,
            areas => WithETag(context, areas.Version, Results.Ok(areas)));
    }

    // API-40.9, design §15.1, §15.3.
    private static async Task<IResult> SetContactsAsync(Guid branchId, SetContactsRequest request, HttpContext context,
        BranchContactService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new ContactUpdate(new BranchVersionedWrite(Caller(context), branchId, version), request);
        return Respond(context, await service.SetAsync(update, context.RequestAborted),
            contacts => WithETag(context, contacts.Version, Results.Ok(contacts)));
    }

    /// <summary>
    /// API-40.13, API-40.14 (design §16.2): each at the version the caller read. 03 §4 marks only publish Idem: a
    /// retried unpublish or archive gets 412 or 404, and the client reads the branch again.
    /// </summary>
    private static void MapPublication(RouteGroupBuilder branches)
    {
        branches.MapPost("/{branchId:guid}/publish", PublishAsync).WithName("PublishMyBranch")
            .RequireIdempotencyKey(WithoutPrivateAddress)
            .Produces<BranchPublicationDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        branches.MapPost("/{branchId:guid}/unpublish", UnpublishAsync).WithName("UnpublishMyBranch")
            .Produces<BranchPublicationDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        branches.MapPost("/{branchId:guid}/archive", ArchiveAsync).WithName("ArchiveMyBranch")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<IResult> PublishAsync(Guid branchId, HttpContext context,
        BranchPublicationService service, ISearchVocabularySource vocabulary)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var write = new BranchVersionedWrite(Caller(context), branchId, version);
        return Respond(context,
            await NamedAfterTheWrite(service.PublishAsync(write, context.RequestAborted), vocabulary, context),
            Published(context));
    }

    private static async Task<IResult> UnpublishAsync(Guid branchId, BranchReasonRequest request,
        HttpContext context, BranchPublicationService service, ISearchVocabularySource vocabulary)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var change = new BranchStatusChange(new BranchVersionedWrite(Caller(context), branchId, version),
            request.Reason);
        return Respond(context,
            await NamedAfterTheWrite(service.UnpublishAsync(change, context.RequestAborted), vocabulary, context),
            Published(context));
    }

    private static async Task<IResult> ArchiveAsync(Guid branchId, BranchReasonRequest request, HttpContext context,
        BranchPublicationService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var change = new BranchStatusChange(new BranchVersionedWrite(Caller(context), branchId, version),
            request.Reason);
        return Respond(context, await service.ArchiveAsync(change, context.RequestAborted),
            _ => Results.NoContent());
    }

    private static Func<BranchPublicationDto, IResult> Published(HttpContext context) =>
        answer => WithVersion(context, answer.Branch, Results.Ok(answer));

    /// <summary>
    /// Security review ST-053 S-53: the idempotency table is not the sealed store, so a replay's stored answer has no
    /// private address (DB-00.9). A replayed create or publish answers without it; the client reads API-40.7 again.
    /// </summary>
    internal static object? WithoutPrivateAddress(object? answer) => answer switch
    {
        ProviderBranchDto branch => branch with { PrivateAddress = null },
        BranchPublicationDto publication => publication with
        {
            Branch = publication.Branch with { PrivateAddress = null }
        },
        _ => answer
    };

    /// <summary>
    /// Security review ST-053 S-62, architect review of c1: once a write has committed, its answer must be stored
    /// whatever happens while its localities are named. A failure there frees the Idempotency-Key, so the client's
    /// retry would write again (a second branch, a second sealed address), and a stuck taxonomy reload would hold
    /// the key IN_PROGRESS. So a write's names are read within this bound and not by the request's token, and an
    /// answer whose names can't be read in time goes unnamed, as for a locality the gazetteer no longer holds.
    /// </summary>
    internal static readonly TimeSpan NamesAfterTheWrite = TimeSpan.FromSeconds(3);

    // ST-053 §33.8 M2: a branch's answers name the localities they hold by id.
    private static async Task<Result<ProviderBranchDto>> Named(Task<Result<ProviderBranchDto>> read,
        ISearchVocabularySource vocabulary, CancellationToken ct)
    {
        var answer = await read;
        return answer.IsSuccess
            ? Result<ProviderBranchDto>.Ok(BranchLocalityNames.Named(answer.Value, await vocabulary.GetAsync(ct)))
            : answer;
    }

    internal static async Task<Result<ProviderBranchDto>> NamedAfterTheWrite(Task<Result<ProviderBranchDto>> write,
        ISearchVocabularySource vocabulary, HttpContext context)
    {
        var answer = await write;
        if (!answer.IsSuccess || await VocabularyAfterTheWriteAsync(vocabulary, context) is not { } names)
            return answer;
        return Result<ProviderBranchDto>.Ok(BranchLocalityNames.Named(answer.Value, names));
    }

    private static async Task<Result<BranchPublicationDto>> NamedAfterTheWrite(
        Task<Result<BranchPublicationDto>> write, ISearchVocabularySource vocabulary, HttpContext context)
    {
        var answer = await write;
        if (!answer.IsSuccess || await VocabularyAfterTheWriteAsync(vocabulary, context) is not { } names)
            return answer;
        return Result<BranchPublicationDto>.Ok(BranchLocalityNames.Named(answer.Value, names));
    }

    private static async Task<SearchVocabulary?> VocabularyAfterTheWriteAsync(ISearchVocabularySource vocabulary,
        HttpContext context)
    {
        using var bound = new CancellationTokenSource(NamesAfterTheWrite);
        try
        {
            // Only the bound's token, never RequestAborted: the catch below would take the client's abort too.
            return await vocabulary.GetAsync(bound.Token);
        }
        catch (OperationCanceledException) when (bound.IsCancellationRequested)
        {
            Logger(context).LogWarning("The localities of a committed branch write were not named within {Seconds} s; "
                + "it was answered without their names.", NamesAfterTheWrite.TotalSeconds);
            return null;
        }
        catch (Exception exception)
        {
            // Architect review of main's c1 code: any other failure here (a taxonomy reload that throws, a cancel
            // from inside the source) would free the key just the same, so the committed write is answered unnamed
            // rather than written again (S-62). The request's own abort never reaches here: the read takes only
            // the bound's token.
            Logger(context).LogWarning(exception, "The localities of a committed branch write could not be named; "
                + "it was answered without their names.");
            return null;
        }
    }

    private static ILogger Logger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(BranchEndpoints));

    private static int? VersionRead(HttpContext context) =>
        ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString());

    private static IResult PreconditionRequired(HttpContext context) =>
        Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
            "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired));

    private static IResult WithVersion(HttpContext context, ProviderBranchDto branch, IResult result) =>
        WithETag(context, branch.Version, result);

    private static IResult WithETag(HttpContext context, int version, IResult result)
    {
        context.Response.Headers.ETag = $"\"{version}\"";
        return result;
    }

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);
}
