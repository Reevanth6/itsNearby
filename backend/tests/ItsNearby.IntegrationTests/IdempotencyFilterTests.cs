using System.Security.Claims;
using System.Text;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-03 filter contract for result shapes the first Idem endpoint (deletion requests, tested over HTTP in
/// AccountDeletionRequestTests) doesn't return: a later endpoint must never fail after its action has committed,
/// or the client's retry would run the action twice.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IdempotencyFilterTests(PostgresFixture database)
{
    public static TheoryData<string> ResultShapes => ["no content", "json without status", "plain object", "empty"];

    [Theory]
    [MemberData(nameof(ResultShapes))]
    public async Task Every_successful_result_shape_is_stored_and_replayed_with_its_status_and_body(string shape)
    {
        await using var host = new AuthTestHost(database);
        var filter = ActivatorUtilities.CreateInstance<IdempotencyFilter>(host.Services);
        var userId = Guid.CreateVersion7().ToString();
        var key = Guid.CreateVersion7().ToString();
        var actionRuns = 0;
        EndpointFilterDelegate action = _ =>
        {
            actionRuns++;
            return ValueTask.FromResult(ResultOf(shape));
        };

        await filter.InvokeAsync(Invocation(host, userId, key), action);
        var replayContext = Invocation(host, userId, key);
        var replay = await filter.InvokeAsync(replayContext, action);

        Assert.Equal(1, actionRuns);
        Assert.Equal("true", replayContext.HttpContext.Response.Headers[Idempotency.ReplayedHeader].ToString());
        var (expectedStatus, expectedBody) = ExpectedReplay(shape);
        Assert.Equal(expectedStatus, Assert.IsAssignableFrom<IStatusCodeHttpResult>(replay).StatusCode);
        Assert.Equal(expectedBody, (replay as ContentHttpResult)?.ResponseContent);
    }

    [Fact]
    public async Task A_guest_with_neither_a_device_nor_an_address_is_a_wiring_bug_not_a_shared_scope()
    {
        // API-03.2 guest scope (ST-080): guests are scoped by device or IP key and must never share one key space.
        await using var host = new AuthTestHost(database);
        var filter = ActivatorUtilities.CreateInstance<IdempotencyFilter>(host.Services);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await filter.InvokeAsync(
            Invocation(host, userId: null, Guid.CreateVersion7().ToString()),
            _ => ValueTask.FromResult<object?>(Results.NoContent())));

        Assert.Contains("neither a device id nor an address", error.Message);
    }

    private static object? ResultOf(string shape) => shape switch
    {
        "no content" => Results.NoContent(),
        "json without status" => Results.Json(new { done = true }),
        "plain object" => new { done = true },
        _ => Results.Empty
    };

    /// <summary>Status and stored body of the replay; jsonb keeps `{"done": true}` with a space.</summary>
    private static (int Status, string? Body) ExpectedReplay(string shape) => shape switch
    {
        "no content" => (StatusCodes.Status204NoContent, null),
        "json without status" or "plain object" => (StatusCodes.Status200OK, """{"done": true}"""),
        _ => (StatusCodes.Status200OK, null)
    };

    private static DefaultEndpointFilterInvocationContext Invocation(AuthTestHost host, string? userId, string key)
    {
        var context = new DefaultHttpContext { RequestServices = host.Services };
        if (userId is not null)
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(IdentityClaims.UserId, userId)], "test")); // the claim the filter scopes by
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/v1/test-idempotent";
        context.Request.Headers[Idempotency.KeyHeader] = key;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"anything":1}"""));
        return new DefaultEndpointFilterInvocationContext(context);
    }
}
