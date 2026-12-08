using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The signed-in caller's user id for modules other than Identity, which issues the access token (ADR-08) and can't
/// be referenced (ARC-02.1). The bearer handler refuses a token without a user id, so a signed-in caller has one.
/// </summary>
public static class SignedInUsers
{
    /// <summary>The access token's user id claim (Identity's <c>IdentityClaims.UserId</c> is this one).</summary>
    public const string UserIdClaim = "sub";

    /// <summary>The caller's user id, or null for a guest.</summary>
    public static Guid? IdOf(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(UserIdClaim)?.Value, out var userId) ? userId : null;

    /// <summary>
    /// The caller's user id when they meet the default authorization policy (a live session and the required
    /// consents, DEC-006), else null. For what an endpoint open to guests offers only to signed-in users, such as the
    /// search history (ENG-02): the endpoint allows anonymous callers, so the gate has not run for it. The policy's
    /// database checks stop when <paramref name="ct"/> does, so a caller can bound them.
    /// </summary>
    public static async Task<Guid?> ConsentedIdOfAsync(HttpContext context, CancellationToken ct)
    {
        if (IdOf(context.User) is not { } userId) return null;
        var services = context.RequestServices;
        var policy = await services.GetRequiredService<IAuthorizationPolicyProvider>().GetDefaultPolicyAsync();
        var result = await services.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(context.User, new CancellableAuthorization(ct), policy);
        return result.Succeeded ? userId : null;
    }

    /// <summary>The user id of a caller the endpoint's authorization has already required to be signed in.</summary>
    public static Guid RequiredIdOf(ClaimsPrincipal user) =>
        IdOf(user) ?? throw new InvalidOperationException("The endpoint must require a signed-in user.");
}

/// <summary>
/// An authorization resource for a check made outside the authorization middleware: the handlers stop their database
/// work when <see cref="Cancellation"/> does, as they stop with the request's <c>RequestAborted</c> otherwise.
/// </summary>
public sealed record CancellableAuthorization(CancellationToken Cancellation)
{
    /// <summary>The token a handler's work stops with: the request's, this resource's, or none.</summary>
    public static CancellationToken Of(object? resource) => resource switch
    {
        HttpContext request => request.RequestAborted,
        CancellableAuthorization bounded => bounded.Cancellation,
        _ => CancellationToken.None
    };
}
