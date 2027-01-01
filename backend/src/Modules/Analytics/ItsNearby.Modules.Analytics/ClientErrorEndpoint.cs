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
/// <c>POST /v1/events/client-error</c> (ST-088, DEC-080, DEC-118; CS-17, NFR-09): a fault in the web, from anyone's
/// browser, or in the Android app when it says <c>platform: "android"</c> (<see cref="AndroidErrorRequest"/>),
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

    internal static readonly JsonSerializerOptions LogJson = new(JsonSerializerDefaults.Web)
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
        if (Parse<ClientErrorSender>(body, ReadJson) is not { } sender) return InvalidWeb(context, services, "body");
        return sender.Platform switch
        {
            null => RecordWeb(context, services, address, body),
            AndroidErrorRules.Platform => RecordAndroid(context, services, address, body),
            _ => InvalidWeb(context, services, "platform")
        };
    }

    private static IResult RecordWeb(HttpContext context, ClientErrorServices services, string address, byte[] body)
    {
        if (Parse<ClientErrorRequest>(body, ReadJson) is not { } report) return InvalidWeb(context, services, "body");
        if (ClientErrorRules.ProblemOf(report) is { } field) return InvalidWeb(context, services, field);

        var page = ClientErrorRules.PageOf(report.Route);
        services.Metrics.Record(report.Kind!, ClientErrorRules.SurfaceOf(page));
        if (services.Quotas.Web.TryTake(FaultOf(address, report, page))) Log(context, services, report, page);
        return Results.Accepted();
    }

    private static IResult RecordAndroid(HttpContext context, ClientErrorServices services, string address,
        byte[] body)
    {
        // Never null: "null" as a whole body has no platform, so it didn't come here.
        if (Parse<AndroidErrorRequest>(body, AndroidErrorReports.ReadJson) is not { } report)
            return InvalidAndroid(context, services, "body");
        if (AndroidErrorRules.ProblemOf(report) is { } field) return InvalidAndroid(context, services, field);
        AndroidErrorReports.Record(address, services, report);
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

    private static T? Parse<T>(byte[] body, JsonSerializerOptions options) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, options);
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

    private static string KnownPlaceOf(ClientErrorStep step, KnownCalls calls) =>
        step.Kind == "page" ? ClientErrorRules.PageOf(step.What) : calls.KnownOrUnknown(step.What!);

    /// <summary>Counted too: it may be an app that says a word this API doesn't know yet (design §9.4).</summary>
    private static IResult InvalidAndroid(HttpContext context, ClientErrorServices services, string field)
    {
        services.Metrics.Record(ClientErrorMetrics.Refused, AndroidErrorRules.Platform);
        return Invalid(context, services, services.Quotas.Android, ("app", field));
    }

    private static IResult InvalidWeb(HttpContext context, ClientErrorServices services, string field) =>
        Invalid(context, services, services.Quotas.Web, ("web", field));

    private static IResult Invalid(HttpContext context, ClientErrorServices services, ClientErrorLogQuota quota,
        (string Sender, string Field) refused)
    {
        // The field's name only: what it held is the sender's text.
        if (quota.TryTakeRefusal(refused.Field))
            services.Logger.LogInformation("Fault report from the {Sender} refused for its {Field}", refused.Sender,
                refused.Field);
        return Refuse(context, ErrorCodes.ValidationFailed, $"{refused.Field} isn't valid.",
            StatusCodes.Status400BadRequest);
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

    /// <summary>The call, if we have such a one. Its ids arrive as <c>{id}</c>, whatever we call them.</summary>
    public string KnownOrUnknown(string call) => _calls.Value.Contains(call) ? call : ClientErrorRules.Unknown;

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex ParameterPattern();
}

/// <summary>Read first, to know whose rules apply. The web's reports have no <c>platform</c>.</summary>
internal sealed record ClientErrorSender(string? Platform);

/// <summary>What the endpoint works with (CS-13: one parameter for them).</summary>
internal sealed record ClientErrorServices(ClientErrorLimiter Limiter, ClientErrorLogQuotas Quotas,
    ClientErrorMetrics Metrics, KnownCalls Calls, ILogger<ClientErrorRequest> Logger);
