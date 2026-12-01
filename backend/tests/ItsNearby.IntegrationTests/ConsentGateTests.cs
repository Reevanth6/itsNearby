using System.Net;
using System.Security.Claims;
using System.Text.Json;
using ItsNearby.Modules.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-016 consent gate (DEC-006; ID-02.0, LEG-02, LEG-04; security review S-1). No gated endpoint exists yet (the
/// first is ST-050 or ST-072), so the gate is tested as the real default policy against the database, its 403
/// answer directly, and the endpoint list pins which endpoints skip it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ConsentGateTests(PostgresFixture database)
{
    private const string Version = "draft-2026-11"; // appsettings.json Identity:Privacy

    [Fact]
    public async Task A_signed_in_user_passes_the_default_policy_only_with_all_three_required_consents()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var user = PrincipalOf(signedIn);

        var withNone = await AuthorizeWithDefaultPolicyAsync(host, user);
        await RecordAsync(host, signedIn, ("TERMS", true), ("PRIVACY", true), ("AGE_18_PLUS", false));
        var under18 = await AuthorizeWithDefaultPolicyAsync(host, user);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await RecordAsync(host, signedIn, ("AGE_18_PLUS", true));
        var withAll = await AuthorizeWithDefaultPolicyAsync(host, user);

        Assert.Contains(withNone.Failure!.FailedRequirements,
            requirement => requirement is RequiredConsentsRequirement);
        Assert.False(under18.Succeeded); // LEG-02: under-18s stay guests
        Assert.True(withAll.Succeeded);
    }

    [Fact]
    public async Task A_guest_never_meets_the_consent_requirement()
    {
        await using var host = new AuthTestHost(database);

        var result = await AuthorizeWithDefaultPolicyAsync(host, new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Contains(result.Failure!.FailedRequirements, requirement => requirement is RequiredConsentsRequirement);
    }

    [Fact]
    public async Task Missing_consents_are_answered_403_consent_required()
    {
        await using var host = new AuthTestHost(database);
        var handler = host.Services.GetRequiredService<IAuthorizationMiddlewareResultHandler>();
        var context = new DefaultHttpContext { RequestServices = host.Services };
        context.Response.Body = new MemoryStream();
        var policy = await host.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();
        var forbidden = PolicyAuthorizationResult.Forbid(
            AuthorizationFailure.Failed([new RequiredConsentsRequirement()]));

        await handler.HandleAsync(_ => Task.CompletedTask, context, policy!, forbidden);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var problem = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);
        Assert.Equal("consent_required", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Only_account_management_skips_the_gate_and_only_guest_endpoints_are_public()
    {
        // Changing either list is a security decision: update DEC-006 or 03 §4 first, then this test.
        await using var host = new AuthTestHost(database);
        var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .ToList();

        var beforeConsents = endpoints
            .Where(endpoint => endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Any(data => data.Policy == ConsentGate.AccountManagementPolicy))
            .Select(Describe).Order();
        var guests = endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(Describe).Order();

        Assert.Equal(
        [
            "DELETE /v1/me/sessions/{id:guid}", "GET /v1/me/", "GET /v1/me/consents", "GET /v1/me/sessions",
            "PATCH /v1/me/", "POST /v1/auth/logout", "POST /v1/auth/step-up", "POST /v1/me/deletion-requests",
            "PUT /v1/me/consents"
        ], beforeConsents);
        Assert.Equal(
        [
            "* {*path:nonfile}", "GET /health/live", "GET /health/ready", "GET /openapi/{documentName}.json",
            "GET /v1/categories", "GET /v1/localities",
            "GET /v2/billing/wallet", // V2 placeholder: guests get 404 feature_disabled while V2 is off (API-01.7)
            "POST /v1/auth/otp/challenges",
            "POST /v1/auth/otp/challenges/{challengeId:guid}/resend", "POST /v1/auth/otp/verify",
            "POST /v1/auth/token/refresh"
        ], guests);
    }

    private static string Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()?.HttpMethods;
        return $"{(methods is null ? "*" : string.Join(",", methods))} {endpoint.RoutePattern.RawText}";
    }

    private static async Task<AuthorizationResult> AuthorizeWithDefaultPolicyAsync(AuthTestHost host,
        ClaimsPrincipal user)
    {
        var policy = await host.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();
        return await host.Services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, null, policy!);
    }

    /// <summary>The caller as the bearer handler builds it: authenticated, with the user and session claims.</summary>
    private static ClaimsPrincipal PrincipalOf(JsonElement signedIn)
    {
        var token = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(AuthTestHost.AccessTokenOf(signedIn));
        return new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(IdentityClaims.UserId, token.Subject),
            new Claim(IdentityClaims.SessionId, token.GetClaim(IdentityClaims.SessionId).Value)
        ], authenticationType: "Bearer"));
    }

    private static async Task RecordAsync(AuthTestHost host, JsonElement signedIn,
        params (string Type, bool Granted)[] consents)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Put, "/v1/me/consents",
            AuthTestHost.AccessTokenOf(signedIn),
            new
            {
                consents = consents.Select(consent =>
                    new { type = consent.Type, granted = consent.Granted, policyVersion = Version })
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
