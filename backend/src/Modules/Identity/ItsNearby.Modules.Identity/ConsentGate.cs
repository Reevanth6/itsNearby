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

public sealed class RequiredConsentsHandler(ConsentService consents)
    : AuthorizationHandler<RequiredConsentsRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        RequiredConsentsRequirement requirement)
    {
        // A guest never meets it; the authenticated-user requirement answers them with 401 first.
        // With endpoint routing the resource is the request, so an abandoned request stops the query.
        var ct = context.Resource is HttpContext httpContext ? httpContext.RequestAborted : CancellationToken.None;
        if (Callers.Read(context.User) is { } caller && await consents.HasRequiredAsync(caller.UserId, ct))
            context.Succeed(requirement);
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
/// Answers a caller who is signed in but missing required consents with 403 <c>consent_required</c> (problem+json,
/// 03 §4.2), so the app shows the consent screen. Every other result keeps ASP.NET's default handling.
/// </summary>
internal sealed class ConsentAwareAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        var isMissingConsents = authorizeResult.AuthorizationFailure?.FailedRequirements
            .OfType<RequiredConsentsRequirement>().Any() ?? false;
        return isMissingConsents
            ? Problems.Write(context, IdentityErrors.ConsentRequired)
            : _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }
}
