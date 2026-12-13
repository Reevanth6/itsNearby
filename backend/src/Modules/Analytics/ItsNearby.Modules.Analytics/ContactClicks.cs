using System.Threading.RateLimiting;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// API-21.6 body. Fields are read as sent and checked here, so each bad one answers the same
/// <c>validation_failed</c> (security review ST-041 S-2); unknown fields are ignored and never stored.
/// </summary>
public sealed record ContactClickRequest(
    string? BranchId, string? Kind, string? AnonSessionId, string? ResultKind, int? RankPosition);

/// <summary>
/// <c>POST /v1/events/contact-click</c> (API-21.6, ADR-12, ENG-04, ST-041): a signed-in user's tap on Call, Directions
/// or WhatsApp, stored as a click in <c>analytics.analytics_events</c> with no user id, IP or phone (ANA rules). The
/// default policy applies (a live session and the required consents, ID-01.1). A branch that isn't public answers
/// 404, as its profile does, and so does Directions to a service-area provider, which has none (LOC-05).
/// </summary>
public static class ContactClickEndpoints
{
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such listing.", StatusCodes.Status404NotFound);

    private static readonly Dictionary<string, string> EventNames = new(StringComparer.Ordinal)
    {
        ["CALL"] = "CALL_CLICK",
        ["DIRECTIONS"] = "DIRECTIONS_CLICK",
        ["WHATSAPP"] = "WHATSAPP_CLICK"
    };

    private static readonly HashSet<string> ResultKinds = new(StringComparer.Ordinal)
    {
        "EXACT_OFFER", "PROVIDER", "POTENTIAL_SELLER"
    };

    // One statement: the branch must be public (the view, ARC-02.3), and Directions needs a storefront point.
    private const string InsertSql = """
        INSERT INTO analytics.analytics_events (id, occurred_at, received_at, event_name, anon_session_id, branch_id,
                                               business_id, result_kind, rank_position)
        SELECT @id, @now, @now, @eventName, @anonSessionId, branch.branch_id, branch.business_id, @resultKind,
               @rankPosition
        FROM provider.v_public_branches branch
        WHERE branch.branch_id = @branchId
          AND (@eventName <> 'DIRECTIONS_CLICK' OR branch.location_type <> 'SERVICE_AREA_ONLY')
        """;

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/v1/events/contact-click", RecordAsync).WithTags("Analytics").WithName("RecordContactClick")
            .Accepts<ContactClickRequest>("application/json").Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static async Task<IResult> RecordAsync(ContactClickRequest request, HttpContext context,
        [AsParameters] ContactClickServices services)
    {
        if (!Guid.TryParse(request.BranchId, out var branchId)) return Problems.ToResult(context, NotFound);
        if (ValidationError(request, services.Options.ContactClicks) is { } error)
            return Problems.ToResult(context, Invalid(error));

        using var lease = services.Limiter.Acquire(SignedInUsers.RequiredIdOf(context.User));
        if (!lease.IsAcquired) return RateLimited(context);

        var now = services.Clock.UtcNow;
        await using var connection = await services.Database.OpenAsync(context.RequestAborted);
        var stored = await connection.ExecuteAsync(new CommandDefinition(InsertSql, new
        {
            id = services.Ids.NewId(),
            now,
            eventName = EventNames[request.Kind!],
            anonSessionId = Guid.Parse(request.AnonSessionId!),
            branchId,
            request.ResultKind,
            rankPosition = (short?)request.RankPosition
        }, cancellationToken: context.RequestAborted));
        return stored == 0 ? Problems.ToResult(context, NotFound) : Results.Accepted();
    }

    /// <summary>
    /// What is wrong with the body, or null (S-2: exact names, a uuid, a position the user can reach).
    /// </summary>
    internal static string? ValidationError(ContactClickRequest request, ContactClickOptions options)
    {
        if (request.Kind is null || !EventNames.ContainsKey(request.Kind))
            return "kind must be CALL, DIRECTIONS or WHATSAPP.";
        if (!Guid.TryParseExact(request.AnonSessionId, "D", out _)) return "anonSessionId must be a uuid.";
        if (request.ResultKind is not null && !ResultKinds.Contains(request.ResultKind))
            return "resultKind must be EXACT_OFFER, PROVIDER or POTENTIAL_SELLER.";
        if (request.RankPosition is { } position && (position < 1 || position > options.MaxRankPosition))
            return $"rankPosition must be from 1 to {options.MaxRankPosition}.";
        return null;
    }

    private static Error Invalid(string message) =>
        new(ErrorCodes.ValidationFailed, message, StatusCodes.Status400BadRequest);

    private static IResult RateLimited(HttpContext context)
    {
        context.Response.Headers.RetryAfter = "60";
        return Problems.ToResult(context,
            new Error(ErrorCodes.RateLimited, "Too many clicks.", StatusCodes.Status429TooManyRequests));
    }
}

/// <summary>What the click endpoint works with (CS-13: one parameter for them).</summary>
internal sealed record ContactClickServices(
    IDbConnectionFactory Database, IIdGenerator Ids, IClock Clock, ContactClickLimiter Limiter,
    AnalyticsOptions Options);

/// <summary>
/// Clicks a user may record a minute (<see cref="ContactClickOptions.PerUserPerMinute"/>), per API replica: N replicas
/// allow N times as many, acceptable for a click counter (architect review ST-041, CS-46) until the limits move to
/// Valkey (ADR-08). Idle users' windows are dropped by the runtime, so it doesn't grow with users.
/// </summary>
public sealed class ContactClickLimiter(AnalyticsOptions options) : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(userId =>
        RateLimitPartition.GetFixedWindowLimiter(userId, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = options.ContactClicks.PerUserPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    public RateLimitLease Acquire(Guid userId) => _limiter.AttemptAcquire(userId);

    public void Dispose() => _limiter.Dispose();
}
