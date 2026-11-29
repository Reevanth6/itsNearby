using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Billing;

/// <summary>
/// Billing (V2): wallet, ledger, payments, invoices, refunds (04, 03 §3.14, §4.16).
/// Every /v2 route answers 404 feature_disabled while the v2_billing flag is OFF (API-01.7).
/// </summary>
public sealed class BillingModule : IModule
{
    public string Schema => "billing";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var v2 = app.MapGroup("/v2").WithTags("Billing (V2)");
        v2.AddEndpointFilter(async (ctx, next) =>
        {
            var flags = ctx.HttpContext.RequestServices.GetRequiredService<IFeatureFlags>();
            return flags.IsEnabled(Flags.V2Billing)
                ? await next(ctx)
                : Problems.ToResult(ctx.HttpContext, new Error(ErrorCodes.FeatureDisabled, "Feature is not enabled.", 404));
        });
        // Placeholder only, so guests see 404 feature_disabled (API-01.7). Real V2 endpoints are signed-in:
        // never put AllowAnonymous on the group, or every endpoint added later would be public.
        v2.MapGet("/billing/wallet", () => Results.Problem("Not implemented", statusCode: 501)).AllowAnonymous();
    }
}
