using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// DEC-006 consent gate (ID-02.0, LEG-02, LEG-04; security review S-1): a signed-in caller needs TERMS, PRIVACY and
/// AGE_18_PLUS granted for their current versions. Part of both the default and the fallback policy, so every signed-in
/// endpoint is gated unless it opts out with <see cref="ConsentGate.AllowBeforeConsents"/>.
/// </summary>
public sealed class RequiredConsentsRequirement : IAuthorizationRequirement;

public sealed class RequiredConsentsHandler(IDbConnectionFactory database, ConsentService consents)
    : AuthorizationHandler<RequiredConsentsRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        RequiredConsentsRequirement requirement)
    {
        // A guest never meets it; the authenticated-user requirement answers them with 401 first.
        if (Callers.Read(context.User) is not { } caller) return;
        // With endpoint routing the resource is the request, so an abandoned request stops the query.
        var hasRequiredConsents = await CancellableAuthorization.CheckAsync(context.Resource, database,
            (connection, ct) => consents.HasRequiredAsync(connection, caller.UserId, ct));
        if (hasRequiredConsents) context.Succeed(requirement);
    }
}

/// <summary>
/// The access token's session is still live: not logged out or revoked, and its user is active (not deleted). The
/// token outlives logout and an account deletion by up to 15 minutes (DB-01.2), so every gated endpoint checks this
/// as the account endpoints do (ID-05.1; ST-033 review). Part of the default, fallback and staff policies.
/// </summary>
public sealed class LiveSessionRequirement : IAuthorizationRequirement;

public sealed class LiveSessionHandler(IDbConnectionFactory database) : AuthorizationHandler<LiveSessionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        LiveSessionRequirement requirement)
    {
        if (Callers.Read(context.User) is not { } caller) return;
        var liveSession = await CancellableAuthorization.CheckAsync(context.Resource, database,
            (connection, ct) => UserAccounts.LiveSessionAsync(connection, transaction: null, caller, ct));
        if (liveSession is not null) context.Succeed(requirement);
    }
}

public static class ConsentGate
{
    /// <summary>Signed in, consents not needed: account management only (DEC-006).</summary>
    public const string AccountManagementPolicy = "account-management";

    /// <summary>
    /// Exempts one account-management endpoint from the consent gate: giving consent, profile and language,
    /// sessions, logout, step-up, deletion and export requests. Never on a route group, so a new endpoint added
    /// to the group is gated by default.
    /// </summary>
    public static RouteHandlerBuilder AllowBeforeConsents(this RouteHandlerBuilder endpoint) =>
        endpoint.RequireAuthorization(AccountManagementPolicy);
}

/// <summary>
/// Answers a signed-in caller the policy refused with problem+json (03 §4.2), in this order: a dead session 401
/// <c>unauthenticated</c> (sign in again), missing consents 403 <c>consent_required</c> (the app shows the consent
/// screen), no staff role 403 <c>forbidden</c>. Every other result keeps ASP.NET's default handling.
/// </summary>
internal sealed class ConsentAwareAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        var failed = authorizeResult.AuthorizationFailure?.FailedRequirements.ToList() ?? [];
        if (failed.OfType<LiveSessionRequirement>().Any())
            return Problems.Write(context, IdentityErrors.SessionInvalid);
        if (failed.OfType<RequiredConsentsRequirement>().Any())
            return Problems.Write(context, IdentityErrors.ConsentRequired);
        if (failed.OfType<StaffRoleRequirement>().Any())
            return Problems.Write(context, IdentityErrors.StaffRoleRequired);
        return failed.OfType<StaffFactorRequirement>().Any()
            ? Problems.Write(context, IdentityErrors.StaffFactorRequired)
            : _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
