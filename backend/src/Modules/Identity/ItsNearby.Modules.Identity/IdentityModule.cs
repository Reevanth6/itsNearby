using System.Threading.RateLimiting;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// Identity &amp; Access: OTP login, sessions, step-up, roles, invitations, consents, deletion
/// (ID-01..05, 03 §3.1, API-10.x).
/// </summary>
public sealed class IdentityModule : IModule
{
    /// <summary>03 §4.3: OTP verify requests per IP per minute.</summary>
    public const string OtpVerifyRateLimitPolicy = "otp-verify";

    public string Schema => "identity";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        var otpOptions = Bind<OtpOptions>(configuration, OtpOptions.Section);
        otpOptions.EnsureValid();
        var sessionOptions = Bind<SessionOptions>(configuration, SessionOptions.Section);
        sessionOptions.EnsureValid();
        var securityOptions = Bind<SecurityOptions>(configuration, SecurityOptions.Section);
        securityOptions.EnsureValid();
        var stepUpOptions = Bind<StepUpOptions>(configuration, StepUpOptions.Section);
        stepUpOptions.EnsureValid();
        var privacyOptions = Bind<PrivacyOptions>(configuration, PrivacyOptions.Section);
        privacyOptions.EnsureValid();
        var staffFactorOptions = Bind<StaffFactorOptions>(configuration, StaffFactorOptions.Section);
        staffFactorOptions.EnsureValid();
        var accessTokens = new AccessTokens(sessionOptions);

        services.AddSingleton(otpOptions).AddSingleton(sessionOptions).AddSingleton(securityOptions)
            .AddSingleton(stepUpOptions).AddSingleton(privacyOptions)
            .AddSingleton<ILegalPolicies>(new ConfiguredLegalPolicies(privacyOptions));
        services.AddSingleton(accessTokens).AddSingleton<SecretHasher>().AddSingleton<OtpLimits>()
            .AddSingleton<OtpDailyCap>();
        services.AddInstrumentsAtStart<OtpMetrics>();
        services.AddSingleton<OtpDispatch>().AddSingleton<OtpChallengeService>().AddSingleton<UserAccounts>();
        services.AddSingleton<SessionService>().AddSingleton<OtpCodeChecker>().AddSingleton<OtpVerifier>();
        services.AddSingleton<StepUpService>()
            .AddSingleton<IStepUpGrants>(provider => provider.GetRequiredService<StepUpService>());
        services.AddSingleton<MeService>().AddSingleton<ConsentService>().AddSingleton<DeletionRequestService>();
        services.AddSingleton<AccountRequestReader>().AddSingleton<DataFileDownload>(); // ST-115
        services.AddSingleton<IStaffQueries, StaffQueries>();
        services.AddSingleton<IProviderRoles, ProviderRoles>();
        // ST-091: the staff second factor; its seed is encrypted like other sensitive columns (DB-00.9).
        services.AddFieldEncryptor(configuration).AddSingleton(staffFactorOptions)
            .AddSingleton<StaffFactorSecrets>().AddSingleton<StaffFactorAudit>()
            .AddSingleton<StaffFactorDependencies>().AddSingleton<StaffFactorService>();
        // ST-081 slice 2: admins find, lock and unlock people, and confirm with their authenticator.
        services.AddSingleton<IStaffEnforcement, StaffEnforcement>().AddSingleton<StaffUserRecorders>()
            .AddSingleton(StaffUserLookupOptions.From(configuration)).AddSingleton<StaffUserDependencies>()
            .AddSingleton<StaffUserReader>().AddSingleton<StaffUserWriter>().AddSingleton<StaffUserService>();
        services.AddHostedService<IdentitySecretsGuard>();
        AddBearerAuthentication(services, accessTokens);
        AddVerifyRateLimit(services, otpOptions);
    }

    /// <summary>
    /// The worker's part of Identity (ARC-04.6 jobs): carrying out deletion and export requests (ST-015, DEC-008).
    /// The worker registers the clock, ids and JobScheduler itself.
    /// </summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration)
    {
        var exportOptions = Bind<DataExportOptions>(configuration, DataExportOptions.Section);
        exportOptions.EnsureValid();
        var retentionOptions = Bind<IdentityRetentionOptions>(configuration, IdentityRetentionOptions.Section);
        retentionOptions.EnsureValid();
        // ST-115 (A-1): a person's file is sealed with this key, so a worker without it refuses to start.
        services.AddSingleton(exportOptions).AddSingleton(retentionOptions).AddFieldEncryptor(configuration);
        services.AddSingleton<IJobHandler, DeletionRequestProcessor>().AddSingleton<IJobHandler, DataExportCleanup>();
        // ARC-04.8 hourly purge of sign-in codes, sessions and expired exports (ST-017).
        services.AddSingleton<IJobHandler, IdentityRetentionCleanup>().AddSingleton(IdentityRetentionCleanup.Schedule);
        services.AddSingleton<IDatabaseGaugeSource, OtpDailyCapGauge>(); // ADR-07's 80 % alert (ST-094)
        // ST-052: an approved claim makes its claimant OWNER (design §7).
        services.AddEventConsumer<OwnerRoleGrant>();
        // BUG-032: who still owns a business, for Provider's consumer of a closed account; then its staff's roles end.
        services.AddSingleton<IProviderRoles, ProviderRoles>();
        services.AddEventConsumer<StaffRolesOfOwnerlessBusiness>();
    }

    /// <summary>
    /// ST-115: the builder of a person's file, which <see cref="DeletionRequestProcessor"/> can't be made without, and
    /// Identity's part of it. The worker adds the other modules' parts (<c>PersonalDataParts</c>).
    /// </summary>
    public static void RegisterPersonalData(IServiceCollection services) =>
        services.AddSingleton<DataFileBuilder>().AddSingleton<IPersonalDataPart, AccountDataPart>();

    /// <summary>
    /// ST-091: the ops command for staff factors (issue, revoke, reset) until API-90.15. Registered only when the
    /// worker runs that command: it alone needs the pepper, so a worker that only runs jobs doesn't.
    /// </summary>
    public static void RegisterStaffFactorCommands(IServiceCollection services, IConfiguration configuration)
    {
        var securityOptions = Bind<SecurityOptions>(configuration, SecurityOptions.Section);
        securityOptions.EnsureValid();
        var staffFactorOptions = Bind<StaffFactorOptions>(configuration, StaffFactorOptions.Section);
        staffFactorOptions.EnsureValid();
        services.TryAddSingleton(securityOptions);
        services.TryAddSingleton<SecretHasher>();
        services.TryAddSingleton(staffFactorOptions);
        services.AddSingleton<StaffFactorCommandDependencies>()
            .AddSingleton<StaffFactorCommands>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        AuthEndpoints.Map(app);
        MeEndpoints.Map(app);
        StaffFactorEndpoints.Map(app);
        StaffUserEndpoints.Map(app);
    }

    private static T Bind<T>(IConfiguration configuration, string section) where T : new()
    {
        var options = new T();
        configuration.GetSection(section).Bind(options);
        return options;
    }

    /// <summary>
    /// JWT access tokens (ADR-08). Every endpoint needs a signed-in user unless it opts out with
    /// AllowAnonymous (03 §1.4 steps 5–6), so a new endpoint is never public by accident. A token without both
    /// the user and session claims is refused here, once, so endpoints can rely on them (Callers.Of).
    /// The same policy also needs a live session and the required consents (DEC-006 consent gate). It is both the
    /// fallback policy (no authorization metadata) and the default policy (a bare RequireAuthorization()), so neither
    /// skips the gate. Account-management endpoints opt out one by one with AllowBeforeConsents and check the session
    /// themselves. Other modules use the policies Identity defines here by name: the default, or
    /// <see cref="StaffAccess.ModeratorOrPlatformAdmin"/> for admin endpoints (DEC-020), which adds the staff role to
    /// the gate. ConsentGateTests fails for any endpoint that skips the gate.
    /// </summary>
    private static void AddBearerAuthentication(IServiceCollection services, AccessTokens accessTokens)
    {
        services.AddAuthorization(authorization =>
        {
            var signedInWithConsents = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
                .AddRequirements(new LiveSessionRequirement(), new RequiredConsentsRequirement()).Build();
            authorization.DefaultPolicy = signedInWithConsents;
            authorization.FallbackPolicy = signedInWithConsents;
            authorization.AddPolicy(ConsentGate.AccountManagementPolicy, policy => policy.RequireAuthenticatedUser());
            var staffRole = new StaffRoleRequirement([StaffAccess.Moderator, StaffAccess.PlatformAdmin]);
            // ST-091: staff endpoints also need a TOTP-verified session; the enrolment endpoints only the role.
            authorization.AddPolicy(StaffAccess.ModeratorOrPlatformAdmin, policy => policy
                .Combine(signedInWithConsents).AddRequirements(staffRole, new StaffFactorRequirement()));
            authorization.AddPolicy(StaffAccess.PlatformAdminOnly, policy => policy
                .Combine(signedInWithConsents).AddRequirements(new StaffRoleRequirement([StaffAccess.PlatformAdmin]),
                    new StaffFactorRequirement()));
            authorization.AddPolicy(StaffFactorEndpoints.EnrolmentPolicy, policy => policy
                .Combine(signedInWithConsents).AddRequirements(staffRole));
        });
        services.AddSingleton<IAuthorizationHandler, LiveSessionHandler>()
            .AddSingleton<IAuthorizationHandler, StaffRoleHandler>()
            .AddSingleton<IAuthorizationHandler, StaffFactorHandler>();
        services.AddSingleton<IAuthorizationHandler, RequiredConsentsHandler>();
        services.Replace(ServiceDescriptor
            .Singleton<IAuthorizationMiddlewareResultHandler, ConsentAwareAuthorizationResultHandler>());
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(bearer =>
        {
            bearer.MapInboundClaims = false;
            bearer.TokenValidationParameters = accessTokens.ValidationParameters;
            bearer.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    if (Callers.Read(context.Principal!) is null) context.Fail("The access token has no session.");
                    return Task.CompletedTask;
                },
                OnChallenge = async context =>
                {
                    context.HandleResponse();
                    await Problems.Write(context.HttpContext,
                        new Error(ErrorCodes.Unauthenticated, "Sign in to continue.", 401));
                }
            };
        });
    }

    private static void AddVerifyRateLimit(IServiceCollection services, OtpOptions otpOptions) =>
        services.Configure<RateLimiterOptions>(rateLimits => rateLimits.AddPolicy(OtpVerifyRateLimitPolicy,
            context => RateLimitPartition.GetFixedWindowLimiter(
                IpPrefixes.KeyOf(context.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = otpOptions.VerifyRequestsPerIpPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                })));
}

/// <summary>Stops startup when local development secrets reach any other environment (ARC-08.2).</summary>
public sealed class IdentitySecretsGuard(IHostEnvironment environment, SecurityOptions securityOptions,
    SessionOptions sessionOptions) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        SecretRules.EnsureNotLocalDevelopment(environment, securityOptions.OtpPepper, sessionOptions.SigningKey);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
