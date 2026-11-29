using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ItsNearby.Modules.Identity;

/// <summary>Identity &amp; Access: OTP login, sessions, step-up, roles, invitations, consents, deletion (ID-01..05, 03 §3.1, API-10.x).</summary>
public sealed class IdentityModule : IModule
{
    public string Schema => "identity";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        var otpOptions = Bind<OtpOptions>(configuration, OtpOptions.Section);
        otpOptions.EnsureValid();
        var sessionOptions = Bind<SessionOptions>(configuration, SessionOptions.Section);
        sessionOptions.EnsureValid();
        var securityOptions = Bind<SecurityOptions>(configuration, SecurityOptions.Section);
        securityOptions.EnsureValid();

        services.AddSingleton(otpOptions).AddSingleton(sessionOptions).AddSingleton(securityOptions);
        services.AddSingleton<SecretHasher>().AddSingleton<AccessTokens>().AddSingleton<OtpLimits>();
        services.AddSingleton<OtpDispatch>().AddSingleton<OtpChallengeService>();
        services.AddSingleton<SessionService>().AddSingleton<OtpVerifier>();
        AddBearerAuthentication(services, sessionOptions);
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => AuthEndpoints.Map(app);

    private static T Bind<T>(IConfiguration configuration, string section) where T : new()
    {
        var options = new T();
        configuration.GetSection(section).Bind(options);
        return options;
    }

    /// <summary>
    /// Validates 15-minute JWT access tokens (ADR-08); a missing or bad token is 401 unauthenticated.
    /// </summary>
    private static void AddBearerAuthentication(IServiceCollection services, SessionOptions sessionOptions)
    {
        var signingKey = new AccessTokens(sessionOptions).SigningKey;
        services.AddAuthorization();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(bearer =>
        {
            bearer.MapInboundClaims = false;
            bearer.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = sessionOptions.Issuer,
                ValidAudience = sessionOptions.Audience,
                IssuerSigningKey = signingKey,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            bearer.Events = new JwtBearerEvents
            {
                OnChallenge = async context =>
                {
                    context.HandleResponse();
                    await Problems.Write(context.HttpContext,
                        new Error(ErrorCodes.Unauthenticated, "Sign in to continue.", 401));
                }
            };
        });
    }
}
