using System.Security.Claims;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>
/// Requests to an endpoint open to guests, whose default policy (DEC-006: a live session and the required consents)
/// a <c>consented</c> claim stands in for here. The check can also be made to fail or to hang until it is cancelled.
/// </summary>
internal sealed class ConsentedCallers : IDisposable
{
    private const string ConsentedClaim = "consented";

    private readonly ServiceProvider services;

    public ConsentedCallers() =>
        services = new ServiceCollection().AddLogging().AddAuthorization(authorization =>
                authorization.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
                    .AddRequirements(Check).Build())
            .BuildServiceProvider();

    public ConsentCheck Check { get; } = new();

    public static Claim[] Consented(Guid userId) => [new("sub", userId.ToString()), new(ConsentedClaim, "true")];

    public static Claim[] WithoutConsents(Guid userId) => [new("sub", userId.ToString())];

    public static Claim[] Guest => [];

    public DefaultHttpContext Request(Claim[] claims, CancellationToken ct = default) => new()
    {
        RequestServices = services,
        RequestAborted = ct,
        User = new ClaimsPrincipal(claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "Bearer"))
    };

    public void Dispose() => services.Dispose();

    internal sealed class ConsentCheck : IAuthorizationRequirement, IAuthorizationHandler
    {
        public Exception? Failure { get; set; }

        public bool IsHanging { get; set; }

        /// <summary>The connection the last check was given to read over, if any.</summary>
        public NpgsqlConnection? Connection { get; private set; }

        public async Task HandleAsync(AuthorizationHandlerContext context)
        {
            Connection = (context.Resource as CancellableAuthorization)?.Connection;
            if (IsHanging) await EndlessWork.UntilCancelledAsync(CancellableAuthorization.Of(context.Resource));
            if (Failure is not null) throw Failure;
            if (context.User.HasClaim(ConsentedClaim, "true")) context.Succeed(this);
        }
    }
}
