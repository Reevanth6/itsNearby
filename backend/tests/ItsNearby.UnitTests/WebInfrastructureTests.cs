using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

public sealed class WebInfrastructureTests
{
    [Fact]
    public async Task Correlation_id_from_the_request_is_reused_and_echoed()
    {
        // ARC-03.1
        var incomingId = Guid.CreateVersion7();
        var context = NewHttpContext();
        context.Request.Headers[CorrelationMiddleware.Header] = incomingId.ToString();
        Guid idSeenByNextMiddleware = Guid.Empty;
        var middleware = new CorrelationMiddleware(
            next: httpContext => { idSeenByNextMiddleware = httpContext.CorrelationId(); return Task.CompletedTask; },
            NullLogger<CorrelationMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(incomingId, idSeenByNextMiddleware);
        Assert.Equal(incomingId.ToString(), context.Response.Headers[CorrelationMiddleware.Header].ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task Missing_or_invalid_correlation_id_is_replaced_with_a_new_uuid_v7(string? incomingHeader)
    {
        var context = NewHttpContext();
        if (incomingHeader is not null)
            context.Request.Headers[CorrelationMiddleware.Header] = incomingHeader;
        var middleware = new CorrelationMiddleware(_ => Task.CompletedTask, NullLogger<CorrelationMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        var assignedId = context.CorrelationId();
        Assert.Equal(7, assignedId.Version);
        Assert.Equal(assignedId.ToString(), context.Response.Headers[CorrelationMiddleware.Header].ToString());
    }

    [Fact]
    public void Correlation_id_is_empty_when_middleware_has_not_run()
    {
        Assert.Equal(Guid.Empty, NewHttpContext().CorrelationId());
    }

    [Fact]
    public void Correlation_id_is_empty_when_the_item_has_the_wrong_type()
    {
        var context = NewHttpContext();
        context.Items[CorrelationMiddleware.Header] = "not-a-guid-object";

        Assert.Equal(Guid.Empty, context.CorrelationId());
    }

    [Fact]
    public async Task Problem_response_follows_the_problem_json_contract()
    {
        // 03 §4.2
        var context = NewHttpContext();
        var correlationId = Guid.CreateVersion7();
        context.Items[CorrelationMiddleware.Header] = correlationId;

        await Problems.Write(context, new Error(ErrorCodes.FeatureDisabled, "Feature is not enabled.", 404));

        Assert.Equal(404, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        var body = await ReadJsonBodyAsync(context);
        Assert.Equal("https://errors.itsnearby.app/feature_disabled", body.GetProperty("type").GetString());
        Assert.Equal("feature disabled", body.GetProperty("title").GetString());
        Assert.Equal(404, body.GetProperty("status").GetInt32());
        Assert.Equal("feature_disabled", body.GetProperty("code").GetString());
        Assert.Equal("Feature is not enabled.", body.GetProperty("detail").GetString());
        Assert.Equal(correlationId, body.GetProperty("correlationId").GetGuid());
        Assert.False(body.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task A_problem_that_lists_its_checks_carries_them_as_errors()
    {
        // 03 §4.2: errors[] of {field, code, message}; API-40.13 lists every check a branch fails.
        var context = NewHttpContext();

        await Problems.Write(context, new Error(ErrorCodes.InvalidStateTransition, "Fix the items listed.", 422)
        {
            Errors = [new FieldError("contacts", "public_phone_missing", "Add a phone number customers can call.")]
        });

        var body = await ReadJsonBodyAsync(context);
        Assert.Equal(422, body.GetProperty("status").GetInt32());
        Assert.Equal("invalid_state_transition", body.GetProperty("code").GetString());
        Assert.Equal("Fix the items listed.", body.GetProperty("detail").GetString());
        Assert.Equal(["type", "title", "status", "code", "detail", "correlationId", "errors"],
            body.EnumerateObject().Select(property => property.Name));
        var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal(["field", "code", "message"], error.EnumerateObject().Select(property => property.Name));
        Assert.Equal(("contacts", "public_phone_missing", "Add a phone number customers can call."),
            (error.GetProperty("field").GetString(), error.GetProperty("code").GetString(),
                error.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task Unhandled_exception_details_are_shown_only_in_development()
    {
        var context = NewHttpContext();
        var handler = new ProblemExceptionHandler(new TestHostEnvironment(Environments.Development),
            NullLogger<ProblemExceptionHandler>.Instance);

        var isHandled = await handler.TryHandleAsync(context, new InvalidOperationException("db down"), CancellationToken.None);

        Assert.True(isHandled);
        Assert.Equal(500, context.Response.StatusCode);
        var body = await ReadJsonBodyAsync(context);
        Assert.Equal("internal_error", body.GetProperty("code").GetString());
        Assert.Equal("db down", body.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("Development", 400, "validation_failed", "Failed to bind parameter \"bool shortcuts\" from \"yes\".")]
    [InlineData("Production", 400, "validation_failed", "A value in the request is not valid.")]
    [InlineData("Production", 408, "validation_failed", "The request could not be processed.")]
    [InlineData("Production", 413, "payload_too_large", "The request body is too large.")]
    [InlineData("Production", 415, "unsupported_media_type", "The request body's media type is not supported.")]
    public async Task A_bad_request_is_a_problem_with_its_own_status_and_code(string environment, int status,
        string code, string detail)
    {
        // 03 §4.2: the caller's mistake, never a 500; 413 and 415 have their own codes.
        var context = NewHttpContext();
        var handler = new ProblemExceptionHandler(new TestHostEnvironment(environment),
            NullLogger<ProblemExceptionHandler>.Instance);

        var isHandled = await handler.TryHandleAsync(context,
            new BadHttpRequestException("Failed to bind parameter \"bool shortcuts\" from \"yes\".", status),
            CancellationToken.None);

        Assert.True(isHandled);
        Assert.Equal(status, context.Response.StatusCode);
        var body = await ReadJsonBodyAsync(context);
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.Equal(detail, body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Unhandled_exception_details_are_hidden_outside_development()
    {
        // 03 §1.4: no internal details leak in Staging/Production.
        var context = NewHttpContext();
        var handler = new ProblemExceptionHandler(new TestHostEnvironment(Environments.Production),
            NullLogger<ProblemExceptionHandler>.Instance);

        await handler.TryHandleAsync(context, new InvalidOperationException("connection string with password"), CancellationToken.None);

        var body = await ReadJsonBodyAsync(context);
        Assert.Equal("An unexpected error occurred.", body.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData(null, false)]
    public void Feature_flags_default_to_off(string? configuredValue, bool expectedEnabled)
    {
        // ARC-08.5, 04 §13
        var settings = new Dictionary<string, string?>();
        if (configuredValue is not null)
            settings[$"FeatureFlags:{Flags.V2Billing}"] = configuredValue;
        var flags = new ConfigFeatureFlags(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

        Assert.Equal(expectedEnabled, flags.IsEnabled(Flags.V2Billing));
    }

    private static DefaultHttpContext NewHttpContext()
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services, Response = { Body = new MemoryStream() } };
    }

    private static async Task<JsonElement> ReadJsonBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return document.RootElement.Clone();
    }
}
