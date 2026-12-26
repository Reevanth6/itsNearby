using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Media;

/// <summary>Media and AI: signed uploads, malware scan, variants, optional AI suggestions (IMG-01..03, 03 §3.5).</summary>
public sealed class MediaModule : IModule
{
    public string Schema => "media";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(MediaOptions.From(configuration)).AddSingleton<MediaUploadService>()
            .AddSingleton<MediaAssetLookup>()
            .AddSingleton<IMediaAssetLookup>(provider => provider.GetRequiredService<MediaAssetLookup>())
            .AddSingleton<IMediaBusinesses>(provider => provider.GetRequiredService<MediaAssetLookup>())
            .AddSingleton<IStoredEvidence, StoredEvidence>();

    /// <summary>
    /// API-60.1–60.3. The fallback policy requires a signed-in user with current consents; each handler checks the
    /// file is the caller's own (API-04.2). Answers hold the caller's own data, so none is stored by a cache.
    /// </summary>
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var media = app.MapGroup("/v1/media").WithTags("Media").AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(invocation);
        });

        media.MapPost("/uploads", async (CreateUploadRequest request, HttpContext context,
                MediaUploadService uploads) =>
                Respond(context, await uploads.CreateAsync(Caller(context), request, context.RequestAborted),
                    created => Results.Created($"/v1/media/{created.MediaId}", created)))
            .WithName("CreateMediaUpload").RequireIdempotencyKey()
            .Produces<CreatedUploadDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        media.MapPost("/{mediaId:guid}/complete", async (Guid mediaId, CompleteUploadRequest request,
                HttpContext context, MediaUploadService uploads) =>
                Respond(context, await uploads.CompleteAsync(Caller(context), mediaId, request,
                    context.RequestAborted), asset => Results.Accepted($"/v1/media/{asset.Id}", asset)))
            .WithName("CompleteMediaUpload").Produces<MediaAssetDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        media.MapGet("/{mediaId:guid}", async (Guid mediaId, HttpContext context, MediaUploadService uploads) =>
                Respond(context, await uploads.GetAsync(Caller(context), mediaId, context.RequestAborted),
                    Results.Ok))
            .WithName("GetMedia").Produces<MediaAssetDto>().ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>The worker's media jobs: the scan of each upload and the hourly purge of unfinished ones.</summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(MediaOptions.From(configuration))
            .AddSingleton<IJobHandler, MediaScanJob>()
            .AddSingleton<IJobHandler, UnfinishedUploadCleanup>().AddSingleton(UnfinishedUploadCleanup.Schedule)
            .AddSingleton<IJobHandler, MediaObjectDeletionJob>().AddEventConsumer<EvidenceDeletion>()
            .AddSingleton<UnheldEvidence>()
            .AddSingleton<IJobHandler, UnheldEvidenceCleanup>().AddSingleton(UnheldEvidenceCleanup.Schedule)
            .AddSingleton<IJobHandler, UnheldEvidenceOwnerJob>()
            .AddEventConsumer<ClosedAccountEvidence>();

    /// <summary>
    /// ST-115: the uploads of a person's file (<see cref="IPersonalDataPart"/>), for the worker's job.
    /// </summary>
    public static void RegisterPersonalData(IServiceCollection services) =>
        services.AddSingleton<IPersonalDataPart, UploadsDataPart>();

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);
}
