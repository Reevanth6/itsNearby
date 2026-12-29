using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-016 consent gate (DEC-006; ID-02.0, LEG-02, LEG-04; security review S-1), tested as the real policy against the
/// database, its 403 answer directly, and every endpoint's effective policy: only account management may skip the
/// gate. The first gated endpoints are ST-033's search history (SearchHistoryApiTests sees their 403).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ConsentGateTests(PostgresFixture database)
{
    private const string Version = "draft-2026-11"; // appsettings.json Identity:Privacy
    private const string NewTermsVersion = "terms-2027-01";

    [Fact]
    public async Task A_signed_in_user_passes_the_gate_only_with_all_three_required_consents()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var user = AuthTestHost.PrincipalOf(signedIn);

        var withNone = await AuthorizeAsync(host, user);
        await RecordAsync(host, signedIn, Version, ("TERMS", true), ("PRIVACY", true), ("AGE_18_PLUS", false));
        var under18 = await AuthorizeAsync(host, user);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await RecordAsync(host, signedIn, Version, ("AGE_18_PLUS", true));
        var withAll = await AuthorizeAsync(host, user);

        Assert.Contains(withNone.Failure!.FailedRequirements,
            requirement => requirement is RequiredConsentsRequirement);
        Assert.False(under18.Succeeded); // LEG-02: under-18s stay guests
        Assert.True(withAll.Succeeded);
    }

    [Fact]
    public async Task A_new_terms_version_shuts_the_gate_until_the_user_consents_again()
    {
        // LEG-04: a material change prompts re-consent; 18+ follows the Terms version.
        var phone = AuthTestHost.NewPhone();
        await using (var before = new AuthTestHost(database))
        {
            var signedIn = await before.SignInAsync(phone);
            await RecordAsync(before, signedIn, Version, ("TERMS", true), ("PRIVACY", true), ("AGE_18_PLUS", true));
        }
        await using var after = new AuthTestHost(database,
            settings: new Dictionary<string, string?> { ["Identity:Privacy:TermsVersion"] = NewTermsVersion });
        var signedInAgain = await after.SignInAsync(phone);

        var beforeReconsent = await AuthorizeAsync(after, AuthTestHost.PrincipalOf(signedInAgain));
        await RecordAsync(after, signedInAgain, NewTermsVersion, ("TERMS", true), ("AGE_18_PLUS", true));
        var afterReconsent = await AuthorizeAsync(after, AuthTestHost.PrincipalOf(signedInAgain));

        Assert.False(beforeReconsent.Succeeded);
        Assert.True(afterReconsent.Succeeded);
    }

    [Fact]
    public async Task An_abandoned_request_stops_the_consent_query()
    {
        // With endpoint routing the authorization resource is the request; its RequestAborted reaches the query.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        using var abandoned = new CancellationTokenSource();
        await abandoned.CancelAsync();
        var request = new DefaultHttpContext { RequestAborted = abandoned.Token };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AuthorizeAsync(host, AuthTestHost.PrincipalOf(signedIn), request));
    }

    [Fact]
    public async Task A_guest_never_meets_the_consent_requirement()
    {
        await using var host = new AuthTestHost(database);

        var result = await AuthorizeAsync(host, new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Contains(result.Failure!.FailedRequirements,
            requirement => requirement is RequiredConsentsRequirement);
    }

    [Fact]
    public async Task Missing_consents_are_answered_403_consent_required()
    {
        await using var host = new AuthTestHost(database);

        var (status, code) = await AnswerToAsync(host, new RequiredConsentsRequirement());

        Assert.Equal((StatusCodes.Status403Forbidden, "consent_required"), (status, code));
    }

    [Fact]
    public async Task A_dead_session_comes_first_and_is_answered_401_unauthenticated()
    {
        // ID-05.1: sign in again; the consent screen would not help a logged-out or deleted account.
        await using var host = new AuthTestHost(database);

        var (status, code) = await AnswerToAsync(host, new RequiredConsentsRequirement(),
            new StaffRoleRequirement([StaffAccess.Moderator]), new LiveSessionRequirement());

        Assert.Equal((StatusCodes.Status401Unauthorized, "unauthenticated"), (status, code));
    }

    [Fact]
    public async Task Consents_come_before_a_missing_staff_role_which_is_answered_403_forbidden()
    {
        await using var host = new AuthTestHost(database);

        var withoutConsents = await AnswerToAsync(host, new StaffRoleRequirement([StaffAccess.Moderator]),
            new RequiredConsentsRequirement());
        var notStaff = await AnswerToAsync(host, new StaffRoleRequirement([StaffAccess.Moderator]));

        Assert.Equal((StatusCodes.Status403Forbidden, "consent_required"), withoutConsents);
        Assert.Equal((StatusCodes.Status403Forbidden, "forbidden"), notStaff);
    }

    [Fact]
    public async Task A_logged_out_session_fails_the_live_session_requirement()
    {
        // ID-05.1: the access token outlives logout by up to 15 minutes; the gate re-reads the session.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        var user = AuthTestHost.PrincipalOf(signedIn);
        var before = await AuthorizeAsync(host, user);

        await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null);
        var after = await AuthorizeAsync(host, user);

        Assert.True(before.Succeeded);
        Assert.Contains(after.Failure!.FailedRequirements, requirement => requirement is LiveSessionRequirement);
    }

    [Theory]
    [InlineData("identity.sessions")]
    [InlineData("identity.consents")]
    public async Task A_gate_that_cannot_read_one_of_its_checks_lets_no_one_in(string unreadableTable)
    {
        // A busy or broken database is never taken for a live session or a given consent: the request ends in an error.
        await using var host = new AuthTestHost(database, settings: new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = $"{database.ConnectionString};Options=-c lock_timeout=500"
        });
        var user = AuthTestHost.PrincipalOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        await using var blocker = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await blocker.ExecuteAsync($"LOCK TABLE {unreadableTable} IN ACCESS EXCLUSIVE MODE", transaction: transaction);

        var failure = await Assert.ThrowsAsync<PostgresException>(() => AuthorizeAsync(host, user));

        Assert.Equal(PostgresErrorCodes.LockNotAvailable, failure.SqlState);
    }

    [Fact]
    public async Task Every_admin_endpoint_needs_a_staff_role_on_top_of_the_gate()
    {
        // 03 §4.15: admin endpoints are for staff (DEC-020 part 5: moderators and platform admins until ST-081).
        await using var host = new AuthTestHost(database);
        var admin = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/v1/admin/", StringComparison.Ordinal))
            .Where(endpoint => !WithoutFactor.Contains(endpoint.RoutePattern.RawText!))
            .ToList();

        Assert.NotEmpty(admin);
        foreach (var endpoint in admin)
        {
            var requirements = (await EffectivePolicyAsync(host, endpoint)).Requirements;
            Assert.False(IsPublic(endpoint), Describe(endpoint));
            Assert.Contains(requirements, requirement => requirement is LiveSessionRequirement);
            Assert.Contains(requirements, requirement => requirement is RequiredConsentsRequirement);
            Assert.Equal(RolesFor(endpoint), Assert.Single(requirements.OfType<StaffRoleRequirement>()).Roles);
            // ST-091: and a session verified with the staff member's authenticator.
            Assert.Contains(requirements, requirement => requirement is StaffFactorRequirement);
        }
    }

    [Fact]
    public async Task Only_the_three_factor_endpoints_skip_the_staff_factor()
    {
        // ST-091 §4: enrolling and verifying can't need a verified factor; nothing else under /v1/admin may skip it.
        await using var host = new AuthTestHost(database);
        var withoutFactor = new List<string>();
        foreach (var endpoint in host.Services.GetRequiredService<EndpointDataSource>().Endpoints
                     .OfType<RouteEndpoint>()
                     .Where(endpoint =>
                         endpoint.RoutePattern.RawText!.StartsWith("/v1/admin/", StringComparison.Ordinal)))
        {
            var requirements = (await EffectivePolicyAsync(host, endpoint)).Requirements;
            Assert.Equal(RolesFor(endpoint), Assert.Single(requirements.OfType<StaffRoleRequirement>()).Roles);
            Assert.Contains(requirements, requirement => requirement is LiveSessionRequirement);
            if (!requirements.OfType<StaffFactorRequirement>().Any()) withoutFactor.Add(endpoint.RoutePattern.RawText!);
        }

        Assert.Equal(WithoutFactor, withoutFactor.Order(StringComparer.Ordinal));
    }

    private static readonly string[] WithoutFactor =
        ["/v1/admin/auth/totp/enrolment", "/v1/admin/auth/totp/enrolment/confirm", "/v1/admin/auth/totp/verify"];

    /// <summary>03 §4.15 "A": a PLATFORM_ADMIN alone, not a MODERATOR (ST-081 design §2).</summary>
    private static readonly string[] AdminOnly =
    [
        "/v1/admin/auth/totp/step-up", "/v1/admin/businesses/{id:guid}/suspend",
        "/v1/admin/businesses/{id:guid}/reinstate", "/v1/admin/branches/{id:guid}/suspend",
        "/v1/admin/branches/{id:guid}/reinstate", "/v1/admin/users/search", "/v1/admin/users/{id:guid}",
        "/v1/admin/users/{id:guid}/lock", "/v1/admin/users/{id:guid}/unlock"
    ];

    private static string[] RolesFor(RouteEndpoint endpoint) => AdminOnly.Contains(endpoint.RoutePattern.RawText!)
        ? [StaffAccess.PlatformAdmin]
        : [StaffAccess.Moderator, StaffAccess.PlatformAdmin];

    [Fact]
    public async Task Both_default_policies_carry_the_gate()
    {
        // A bare RequireAuthorization() uses the default policy; an endpoint with no metadata uses the fallback.
        await using var host = new AuthTestHost(database);
        var provider = PolicyProvider(host);

        var defaultPolicy = await provider.GetDefaultPolicyAsync();
        var fallbackPolicy = await provider.GetFallbackPolicyAsync();

        Assert.NotNull(fallbackPolicy);
        foreach (var policy in new[] { defaultPolicy, fallbackPolicy })
        {
            Assert.Contains(policy.Requirements, requirement => requirement is LiveSessionRequirement);
            Assert.Contains(policy.Requirements, requirement => requirement is RequiredConsentsRequirement);
        }
    }

    [Fact]
    public async Task Only_account_management_skips_the_gate_and_only_guest_endpoints_are_public()
    {
        // Changing either list is a security decision: update DEC-006 or 03 §4 first, then this test.
        await using var host = new AuthTestHost(database);
        var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .ToList();
        var guests = endpoints.Where(IsPublic).Select(Describe).Order().ToList();

        var notGated = new List<string>();
        foreach (var endpoint in endpoints.Where(endpoint => !IsPublic(endpoint)))
        {
            var policy = await EffectivePolicyAsync(host, endpoint);
            if (!policy.Requirements.OfType<RequiredConsentsRequirement>().Any()) notGated.Add(Describe(endpoint));
        }

        Assert.Equal(
        [
            "DELETE /v1/me/sessions/{id:guid}", "GET /v1/me/", "GET /v1/me/account-closure", "GET /v1/me/consents",
            "GET /v1/me/data-exports/{id:guid}", "GET /v1/me/deletion-requests", "GET /v1/me/sessions",
            "PATCH /v1/me/", "POST /v1/auth/logout", "POST /v1/auth/step-up", "POST /v1/me/deletion-requests",
            "PUT /v1/me/consents"
        ], notGated.Order());
        Assert.Equal(
        [
            "* {*path:nonfile}", "GET /health/live", "GET /health/ready", "GET /openapi/{documentName}.json",
            "GET /v1/branches/{branchId}", // ST-040: API-21.1 (G)
            "GET /v1/branches/{branchId}/offers", // ST-060 slice 4: API-21.2 (G)
            "GET /v1/businesses/{businessId}", // ST-040: API-21.4 (G)
            "GET /v1/categories", "GET /v1/categories/{id:guid}", // DEC-010
            "GET /v1/categories/by-slug/{slug}", // ST-042: the web's category pages
            "GET /v1/category-clusters",
            "GET /v1/discovery/home", // ST-119: the home's nearby shops, the same for every caller (ID-01.1)
            "GET /v1/geocode/approximate-area", "GET /v1/geocode/reverse", // ST-021
            "GET /v1/legal/policies", // ST-080: the legal pages and the apps
            "GET /v1/localities", // ST-021
            "GET /v1/localities/by-slug/{slug}", // ST-042: the web's category × locality pages
            "GET /v1/offers/{offerId}", // ST-060 slice 4: API-21.3 (G)
            "GET /v1/search", // ST-032: guests search too (ID-01.1); signed-in users only page deeper (SRCH-X4)
            "GET /v1/search/suggestions", // ST-033: guests too (ID-01.1); signed-in users also see their recents
            "GET /v1/sitemap/branches", "GET /v1/sitemap/category-localities", // ST-042: the web's sitemap
            "GET /v1/sitemap/category-localities/{categorySlug}", // DEC-043: a category's areas for its pages
            "GET /v2/billing/wallet", // V2 placeholder: guests get 404 feature_disabled while V2 is off (API-01.7)
            "POST /v1/auth/otp/challenges", "POST /v1/auth/otp/challenges/{challengeId:guid}/resend",
            "POST /v1/auth/otp/verify", "POST /v1/auth/token/refresh",
            "POST /v1/events/client-error", // ST-088, DEC-080: a fault in the web, from anyone's browser
            "POST /v1/grievances/", "POST /v1/grievances/status", // ST-080: LEG-01, guests too
            "POST /v1/reports" // ST-071, DEC-093: API-70.7 (G), the same for everyone and never tied to an account
        ], guests);
    }

    /// <summary>The status and problem code the gate answers when the policy fails these requirements.</summary>
    private static async Task<(int Status, string? Code)> AnswerToAsync(AuthTestHost host,
        params IAuthorizationRequirement[] failed)
    {
        var handler = host.Services.GetRequiredService<IAuthorizationMiddlewareResultHandler>();
        var context = new DefaultHttpContext { RequestServices = host.Services };
        context.Response.Body = new MemoryStream();
        var policy = await PolicyProvider(host).GetDefaultPolicyAsync();

        await handler.HandleAsync(_ => Task.CompletedTask, context, policy,
            PolicyAuthorizationResult.Forbid(AuthorizationFailure.Failed(failed)));

        context.Response.Body.Position = 0;
        var problem = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);
        return (context.Response.StatusCode, problem.GetProperty("code").GetString());
    }

    private static bool IsPublic(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    /// <summary>
    /// The policy the authorization middleware applies. CombineAsync applies the fallback itself when the endpoint
    /// has no authorization metadata, as the middleware does. The middleware's IAuthorizationRequirementData step is
    /// left out: it can only add requirements, never drop the gate.
    /// </summary>
    private static async Task<AuthorizationPolicy> EffectivePolicyAsync(AuthTestHost host, RouteEndpoint endpoint)
    {
        var provider = PolicyProvider(host);
        var policy = await AuthorizationPolicy.CombineAsync(provider,
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
        return policy ?? throw new InvalidOperationException($"{Describe(endpoint)} has no authorization policy.");
    }

    private static string Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        return $"{(methods is null ? "*" : string.Join(",", methods))} {endpoint.RoutePattern.RawText}";
    }

    private static IAuthorizationPolicyProvider PolicyProvider(AuthTestHost host) =>
        host.Services.GetRequiredService<IAuthorizationPolicyProvider>();

    /// <summary>Evaluates the default signed-in policy, which carries the gate.</summary>
    private static async Task<AuthorizationResult> AuthorizeAsync(AuthTestHost host, ClaimsPrincipal user,
        object? resource = null)
    {
        var policy = await PolicyProvider(host).GetDefaultPolicyAsync();
        return await host.Services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, resource, policy);
    }

    private static async Task RecordAsync(AuthTestHost host, JsonElement signedIn, string policyVersion,
        params (string Type, bool Granted)[] consents)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Put, "/v1/me/consents",
            AuthTestHost.AccessTokenOf(signedIn),
            new
            {
                consents = consents.Select(consent =>
                    new { type = consent.Type, granted = consent.Granted, policyVersion })
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
