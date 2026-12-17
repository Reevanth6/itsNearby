using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Infrastructure;

/// <summary>Reads or creates X-Correlation-Id and echoes it on the response (ARC-03.1).</summary>
public sealed class CorrelationMiddleware(RequestDelegate next, ILogger<CorrelationMiddleware> logger)
{
    public const string Header = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Guid.TryParse(context.Request.Headers[Header], out var parsed) ? parsed : Guid.CreateVersion7();
        context.Items[Header] = correlationId;
        context.Response.Headers[Header] = correlationId.ToString();
        // The exception handler clears response headers before writing a 500, so re-apply the id just before
        // the response starts. Error responses are exactly where support needs it.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = correlationId.ToString();
            return Task.CompletedTask;
        });
        using (logger.BeginScope(new Dictionary<string, object> { ["correlationId"] = correlationId }))
            await next(context);
    }
}

public static class HttpContextExtensions
{
    public static Guid CorrelationId(this HttpContext ctx) =>
        ctx.Items.TryGetValue(CorrelationMiddleware.Header, out var v) && v is Guid g ? g : Guid.Empty;
}

/// <summary>
/// Unhandled exception → 500 internal_error problem+json; a bad request (a value that doesn't bind, a malformed or
/// oversized body) → its 4xx with the 03 §4.2 code. No details outside Development (03 §1.4).
/// </summary>
public sealed class ProblemExceptionHandler(IHostEnvironment env, ILogger<ProblemExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        if (ex is BadHttpRequestException badRequest)
        {
            // The caller's mistake, not a fault. The message quotes the value sent, so it is not logged (PII).
            logger.LogInformation("Request refused as invalid ({Status})", badRequest.StatusCode);
            var (code, detail) = DescribeBadRequest(badRequest.StatusCode);
            await Problems.Write(ctx,
                new Error(code, env.IsDevelopment() ? ex.Message : detail, badRequest.StatusCode));
            return true;
        }
        logger.LogError(ex, "Unhandled exception");
        await Problems.Write(ctx, new Error(ErrorCodes.InternalError,
            env.IsDevelopment() ? ex.Message : "An unexpected error occurred.", 500));
        return true;
    }

    /// <summary>
    /// 03 §4.2: an oversized body and an unsupported media type have their own codes. Routing's own 415 only sets the
    /// status and loses to the fallback route (404, Program.cs); the 415 arm is reached when routing has matched the
    /// endpoint and its body binder then refuses the media type.
    /// </summary>
    private static (string Code, string Detail) DescribeBadRequest(int status) => status switch
    {
        StatusCodes.Status400BadRequest => (ErrorCodes.ValidationFailed, "A value in the request is not valid."),
        StatusCodes.Status413PayloadTooLarge => (ErrorCodes.PayloadTooLarge, "The request body is too large."),
        StatusCodes.Status415UnsupportedMediaType =>
            (ErrorCodes.UnsupportedMediaType, "The request body's media type is not supported."),
        // 408 (the body took too long), 411 and the like: not a bad value, but still the caller's request.
        _ => (ErrorCodes.ValidationFailed, "The request could not be processed.")
    };
}

/// <summary>problem+json error contract (03 §4.2).</summary>
public static class Problems
{
    private const string ContentType = "application/problem+json";

    public static Task Write(HttpContext ctx, Error error) => ToResult(ctx, error).ExecuteAsync(ctx);

    public static IResult ToResult(HttpContext ctx, Error error) =>
        Results.Json(Body(ctx, error), statusCode: error.Status, contentType: ContentType);

    private static object Body(HttpContext ctx, Error error)
    {
        var type = $"https://errors.itsnearby.app/{error.Code}";
        var title = error.Code.Replace('_', ' ');
        var correlationId = ctx.CorrelationId();
        // errors[] only when the error lists its checks, so every other answer keeps its shape (API-01.5).
        return error.Errors is { } errors
            ? new
            {
                type, title, status = error.Status, code = error.Code, detail = error.Message, correlationId, errors
            }
            : (object)new
            {
                type, title, status = error.Status, code = error.Code, detail = error.Message, correlationId
            };
    }
}
