using System.Security.Claims;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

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

        var consented = await SignedInUsers.ConsentedIdOfAsync(Request(services, withConsents));
        var notConsented = await SignedInUsers.ConsentedIdOfAsync(Request(services, [new("sub", userId.ToString())]));
        var guest = await SignedInUsers.ConsentedIdOfAsync(Request(services, []));

        Assert.Equal(userId, consented);
        Assert.Null(notConsented);
        Assert.Null(guest);
    }

    private static DefaultHttpContext Request(IServiceProvider services, Claim[] claims) => new()
    {
        RequestServices = services,
        User = new ClaimsPrincipal(claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "Bearer"))
    };
}
