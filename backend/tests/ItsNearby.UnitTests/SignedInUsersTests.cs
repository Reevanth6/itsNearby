using System.Security.Claims;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>How modules other than Identity read the signed-in caller's user id (ADR-08, ARC-02.1; ST-033).</summary>
public sealed class SignedInUsersTests
{
    [Fact]
    public void A_signed_in_caller_has_the_user_id_of_the_access_tokens_sub_claim()
    {
        var userId = Guid.CreateVersion7();
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString())], "Bearer"));

        Assert.Equal(userId, SignedInUsers.IdOf(caller));
        Assert.Equal(userId, SignedInUsers.RequiredIdOf(caller));
    }

    [Fact]
    public void A_guest_or_a_claim_that_is_not_an_id_has_no_user_id()
    {
        var guest = new ClaimsPrincipal(new ClaimsIdentity());
        var malformed = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "someone")], "Bearer"));

        Assert.Null(SignedInUsers.IdOf(guest));
        Assert.Null(SignedInUsers.IdOf(malformed));
        // An endpoint that reads it this way must have required a signed-in caller.
        Assert.Throws<InvalidOperationException>(() => SignedInUsers.RequiredIdOf(guest));
    }

    [Fact]
    public async Task Only_a_caller_who_meets_the_default_policy_counts_as_signed_in_on_a_guest_endpoint()
    {
        // DEC-006: on an endpoint open to guests, a signed-in caller without the consents gets no signed-in feature.
        await using var services = new ServiceCollection().AddLogging().AddAuthorization(authorization =>
                authorization.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
                    .RequireClaim("consented").Build())
            .BuildServiceProvider();
        var userId = Guid.CreateVersion7();
        Claim[] withConsents = [new("sub", userId.ToString()), new("consented", "true")];

        var consented = await SignedInUsers.ConsentedIdOfAsync(Request(services, withConsents), CancellationToken.None);
        var notConsented = await SignedInUsers.ConsentedIdOfAsync(Request(services, [new("sub", userId.ToString())]),
            CancellationToken.None);
        var guest = await SignedInUsers.ConsentedIdOfAsync(Request(services, []), CancellationToken.None);

        Assert.Equal(userId, consented);
        Assert.Null(notConsented);
        Assert.Null(guest);
    }

    [Fact]
    public async Task The_check_passes_its_bound_to_the_policys_handlers()
    {
        // A check outside the middleware has no request to read RequestAborted from (ST-033, bounded recording).
        var handler = new CancellationReader();
        await using var services = new ServiceCollection().AddLogging().AddAuthorization(authorization =>
                authorization.DefaultPolicy = new AuthorizationPolicyBuilder().AddRequirements(handler).Build())
            .BuildServiceProvider();
        using var bound = new CancellationTokenSource();

        await SignedInUsers.ConsentedIdOfAsync(Request(services, [new("sub", Guid.CreateVersion7().ToString())]),
            bound.Token);

        Assert.Equal(bound.Token, handler.Seen);
    }

    [Fact]
    public void A_handler_reads_the_requests_abort_token_or_none_from_other_resources()
    {
        using var aborted = new CancellationTokenSource();
        var request = new DefaultHttpContext { RequestAborted = aborted.Token };

        Assert.Equal(aborted.Token, CancellableAuthorization.Of(request));
        Assert.Equal(CancellationToken.None, CancellableAuthorization.Of(new object()));
        Assert.Equal(CancellationToken.None, CancellableAuthorization.Of(null));
    }

    [Fact]
    public async Task A_handler_reads_over_the_checks_connection_or_else_over_one_of_its_own()
    {
        // CS-45: a caller that already holds a connection (the search history, DEC-025 item 2) never waits for another.
        using var bound = new CancellationTokenSource();
        await using var shared = new NpgsqlConnection();
        var connections = new FakeConnections();

        var overShared = await CancellableAuthorization.CheckAsync(new CancellableAuthorization(bound.Token, shared),
            connections, ConnectionAndCancellation);
        Assert.Equal(0, connections.OpenCount);
        var overItsOwn = await CancellableAuthorization.CheckAsync(new CancellableAuthorization(bound.Token),
            connections, ConnectionAndCancellation);

        Assert.Equal((shared, bound.Token), overShared);
        Assert.Equal(1, connections.OpenCount);
        Assert.Equal((connections.Latest!, bound.Token), overItsOwn);

        static Task<(NpgsqlConnection, CancellationToken)> ConnectionAndCancellation(NpgsqlConnection connection,
            CancellationToken ct) => Task.FromResult((connection, ct));
    }

    private sealed class CancellationReader : IAuthorizationRequirement, IAuthorizationHandler
    {
        public CancellationToken Seen { get; private set; }

        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            Seen = CancellableAuthorization.Of(context.Resource);
            context.Succeed(this);
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext Request(IServiceProvider services, Claim[] claims) => new()
    {
        RequestServices = services,
        User = new ClaimsPrincipal(claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "Bearer"))
    };
}
