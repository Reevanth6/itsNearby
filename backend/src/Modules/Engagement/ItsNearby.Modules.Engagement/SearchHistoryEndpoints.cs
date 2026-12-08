using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Engagement;

/// <summary>The body of <c>PUT /v1/me/search-history/settings</c>.</summary>
public sealed record SearchHistorySettingsRequest(bool? IsRecordingEnabled);

/// <summary>
/// API-30.7 (ENG-02, DEC-020): the signed-in user's search history, newest first, and its recording setting. Signed-in
/// only, behind the consent gate (DEC-006). Each user reaches only their own entries: another user's entry id is a
/// 404, as an unknown one is (03 §4.1). The recording setting's endpoints are not in 03 §4.9 yet (ST-086).
/// </summary>
public static class SearchHistoryEndpoints
{
    private static readonly Error EntryNotFound =
        new(ErrorCodes.NotFound, "There is no such search in your history.", 404);

    private static readonly Error RecordingSettingMissing =
        new(ErrorCodes.ValidationFailed, "isRecordingEnabled is required.", 400);

    public static void Map(IEndpointRouteBuilder app)
    {
        // The user's own searches: never stored by a browser or proxy (05 §4).
        var history = app.MapGroup("/v1/me/search-history").WithTags("Me").RequireAuthorization()
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });
        history.MapGet("", ListAsync).WithName("ListSearchHistory").Produces<Page<RecentSearch>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        history.MapDelete("", ClearAsync).WithName("ClearSearchHistory").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        history.MapDelete("/{id:guid}", RemoveAsync).WithName("RemoveSearchHistoryEntry")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        history.MapGet("/settings", GetSettingsAsync).WithName("GetSearchHistorySettings")
            .Produces<SearchHistorySettings>().ProducesProblem(StatusCodes.Status401Unauthorized);
        history.MapPut("/settings", SaveSettingsAsync).WithName("SaveSearchHistorySettings")
            .Produces<SearchHistorySettings>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> ListAsync(HttpContext context, SearchHistoryStore store, CancellationToken ct) =>
        Results.Ok(new Page<RecentSearch>(
            await store.RecentAsync(SignedInUsers.RequiredIdOf(context.User), ct), NextCursor: null));

    private static async Task<IResult> ClearAsync(HttpContext context, SearchHistoryStore store, CancellationToken ct)
    {
        await store.ClearAsync(SignedInUsers.RequiredIdOf(context.User), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveAsync(Guid id, HttpContext context, SearchHistoryStore store,
        CancellationToken ct) =>
        await store.RemoveAsync(SignedInUsers.RequiredIdOf(context.User), id, ct)
            ? Results.NoContent()
            : Problems.ToResult(context, EntryNotFound);

    private static async Task<IResult> GetSettingsAsync(HttpContext context, SearchHistoryStore store,
        CancellationToken ct) =>
        Results.Ok(await store.GetSettingsAsync(SignedInUsers.RequiredIdOf(context.User), ct));

    private static async Task<IResult> SaveSettingsAsync(SearchHistorySettingsRequest request, HttpContext context,
        SearchHistoryStore store, CancellationToken ct) =>
        request.IsRecordingEnabled is { } isRecordingEnabled
            ? Results.Ok(await store.SaveSettingsAsync(SignedInUsers.RequiredIdOf(context.User),
                new SearchHistorySettings(isRecordingEnabled), ct))
            : Problems.ToResult(context, RecordingSettingMissing);
}
