using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// <c>POST /v1/events/client-error</c> (ST-088, DEC-080; CS-17, NFR-09): a fault in the web, from anyone's browser,
/// counted for the alert and written as one log line for whoever fixes it. Nothing is stored, and the line doesn't say
/// who it was, though the correlation id of a failed call leads to our own lines about that call, which hold a
/// signed-in user's id hashed. The address is used for the limit and the user agent for its family and version;
/// neither is kept.
/// It has its own limit in place of the guests' one, so a failing page doesn't cost the visitor their searches (S-2).
/// </summary>
public static class ClientErrorEndpoint
{
    /// <summary>More than the largest honest report; checked before the body is parsed.</summary>
    public const int MaximumBodyBytes = 8 * 1024;

    private static readonly JsonSerializerOptions ReadJson = new(JsonSerializerDefaults.Web);

    private static readonly JsonSerializerOptions LogJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/v1/events/client-error", RecordAsync).WithTags("Analytics").WithName("RecordClientError")
            .AllowAnonymous().DisableRateLimiting().WithoutUserLogScope()
            // Also what refuses any other type (404, Program.cs's fallback): one that another site's page could send
            // without asking us first (CORS).
            .Accepts<ClientErrorRequest>("application/json").Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static async Task<IResult> RecordAsync(HttpContext context,
        [AsParameters] ClientErrorServices services)
    {
        var address = IpPrefixes.KeyOf(context.Connection.RemoteIpAddress);
        if (!services.Limiter.TryAcquire(address))
        {
            context.Response.Headers.RetryAfter = "60";
            return Refuse(context, ErrorCodes.RateLimited, "Too many reports.", StatusCodes.Status429TooManyRequests);
        }
        if (await ReadAsync(context.Request, context.RequestAborted) is not { } body)
            return Refuse(context, ErrorCodes.PayloadTooLarge, "The report is too large.",
                StatusCodes.Status413PayloadTooLarge);
        if (Parse(body) is not { } report) return Invalid(context, services, "body");
        if (ClientErrorRules.ProblemOf(report) is { } field) return Invalid(context, services, field);

        var page = ClientErrorRules.PageOf(report.Route);
        services.Metrics.Record(report.Kind!, ClientErrorRules.SurfaceOf(page));
        if (services.Quota.TryTake(FaultOf(address, report, page))) Log(context, services, report, page);
        return Results.Accepted();
    }

    /// <summary>The body, or null when it is over the limit, whatever its Content-Length says.</summary>
    private static async Task<byte[]?> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > MaximumBodyBytes) return null;
        var buffer = new byte[MaximumBodyBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        return length > MaximumBodyBytes ? null : buffer[..length];
    }

    private static ClientErrorRequest? Parse(byte[] body)
    {
        try
        {
            return JsonSerializer.Deserialize<ClientErrorRequest>(body, ReadJson);
        }
        catch (JsonException)
        {
            return null; // its text quotes the body, so only "body" is said and logged
        }
    }

    /// <summary>Two reports with the same page, kind, names and first place are one fault (design §4).</summary>
    private static ReportedFault FaultOf(string address, ClientErrorRequest report, string page)
    {
        var listed = string.Join('|', page, report.Kind, report.Name, report.Problem);
        return new ReportedFault(address, listed, string.Join('|', listed, report.Symbol,
            ClientErrorRules.CodeOf(report.Code), report.ReactCode, report.Frames?.FirstOrDefault()));
    }

    /// <summary>The checked fields again, with the pages and calls we know; the line holds nothing else.</summary>
    private static void Log(HttpContext context, ClientErrorServices services, ClientErrorRequest report, string page)
    {
        var userAgent = context.Request.Headers.UserAgent.ToString();
        var details = JsonSerializer.Serialize(new
        {
            report.Release, report.ReactCode, report.Problem, report.Symbol,
            UnreadAnswer = ClientErrorRules.CodeOf(report.Code),
            Frames = report.Frames?.Select(frame => frame! with { File = ClientErrorRules.FileOf(frame.File!) }),
            Steps = report.Steps?.Select(step => step! with { What = KnownPlaceOf(step, services.Calls) }),
            Browser = BrowserNames.BrowserOf(userAgent), System = BrowserNames.SystemOf(userAgent),
            report.Screen, report.Locale, report.IsOnline, report.IsSignedIn
        }, LogJson);
        // A value of its own, as a Guid: in the text, the redactor could take its digits for a phone (S-5).
        Guid? failedCall = report.CorrelationId is { } id ? Guid.Parse(id) : null;
        services.Logger.LogWarning("Web fault {Kind} {ErrorName} on {Page}, failed call {FailedCallId}: {Details}",
            report.Kind, report.Name, page, failedCall, details);
    }

    /// <summary>
    /// A step's page or call, if we have such a one. A call's ids arrive as <c>{id}</c>, whatever we call them.
    /// </summary>
    private static string KnownPlaceOf(ClientErrorStep step, KnownCalls calls)
    {
        if (step.Kind == "page") return ClientErrorRules.PageOf(step.What);
        return calls.Contains(step.What!) ? step.What! : ClientErrorRules.Unknown;
    }

    private static IResult Invalid(HttpContext context, ClientErrorServices services, string field)
    {
        // The field's name only: what it held is the sender's text.
        if (services.Quota.TryTakeRefusal(field))
            services.Logger.LogInformation("A web fault report was refused for its {Field}", field);
        return Refuse(context, ErrorCodes.ValidationFailed, $"{field} isn't valid.", StatusCodes.Status400BadRequest);
    }

    private static IResult Refuse(HttpContext context, string code, string message, int status) =>
        Problems.ToResult(context, new Error(code, message, status));
}

/// <summary>Our API's paths, each parameter as <c>{id}</c>; worked out once, at the first report that asks.</summary>
public sealed partial class KnownCalls(EndpointDataSource endpoints)
{
    private readonly Lazy<HashSet<string>> _calls = new(() => endpoints.Endpoints.OfType<RouteEndpoint>()
        .Select(endpoint => "/" + ParameterPattern().Replace(endpoint.RoutePattern.RawText!, "{id}").Trim('/'))
        .ToHashSet(StringComparer.Ordinal));

    public bool Contains(string call) => _calls.Value.Contains(call);

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex ParameterPattern();
}

/// <summary>What the endpoint works with (CS-13: one parameter for them).</summary>
internal sealed record ClientErrorServices(ClientErrorLimiter Limiter, ClientErrorLogQuota Quota,
    ClientErrorMetrics Metrics, KnownCalls Calls, ILogger<ClientErrorRequest> Logger);
