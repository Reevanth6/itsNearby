using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Support;

/// <summary>
/// LEG-01, API-70.12 (ST-080): grievances from guests and users, their status, and the published policies. Open to
/// guests. A signed-in caller is not held to the consent gate: a complaint is taken whatever the caller has accepted.
/// Responses are never cached (05 §4), and request bodies here are never logged (S-7).
/// </summary>
public static class GrievanceEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var grievances = app.MapGroup("/v1/grievances").WithTags("Grievances").AllowAnonymous()
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });
        grievances.MapPost("", RaiseAsync).WithName("RaiseGrievance").RequireIdempotencyKey()
            .Produces<GrievanceReceipt>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        grievances.MapPost("/status", StatusAsync).WithName("GetGrievanceStatus").Produces<GrievanceStatus>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        app.MapGet("/v1/legal/policies", Policies).WithTags("Legal").WithName("GetLegalPolicies").AllowAnonymous()
            .Produces<LegalPoliciesResponse>();
    }

    private static async Task<IResult> RaiseAsync(GrievanceRequest request, HttpContext context,
        GrievanceIntake intake, GuestKeys guestKeys, CancellationToken ct)
    {
        var userId = SignedInUsers.IdOf(context.User);
        var checkedGrievance = GrievanceValidation.Check(request, isSignedIn: userId is not null);
        if (!checkedGrievance.IsSuccess) return Problems.ToResult(context, checkedGrievance.Error);
        // A guest is counted by device and IP; a signed-in user by account only, and keeps no guest keys.
        var caller = userId is null
            ? new GrievanceCaller(null, guestKeys.DeviceKeyOf(context), guestKeys.IpKeyOf(context))
            : new GrievanceCaller(userId, null, null);
        var outcome = await intake.RaiseAsync(checkedGrievance.Value, caller, context.CorrelationId(), ct);
        return outcome.IsSuccess
            // No Location: a ticket is read through POST /status, so the contact stays out of URLs (S-4).
            ? Results.Json(outcome.Value, statusCode: StatusCodes.Status201Created)
            : Refusal(context, outcome.Error, outcome.RetryAfterSeconds);
    }

    private static async Task<IResult> StatusAsync(GrievanceStatusRequest request, HttpContext context,
        GrievanceLookup lookup, GuestKeys guestKeys, CancellationToken ct)
    {
        var caller = new LookupCaller(SignedInUsers.IdOf(context.User), guestKeys.IpKeyOf(context));
        var outcome = await lookup.StatusAsync(request, caller, ct);
        return outcome.IsSuccess
            ? Results.Ok(outcome.Value)
            : Refusal(context, outcome.Error, outcome.RetryAfterSeconds);
    }

    private static IResult Policies(ILegalPolicies policies, GrievanceOptions options, OperatorOptions company) =>
        Results.Ok(new LegalPoliciesResponse(
            policies.Current().Select(policy => new PolicyDto(policy.Type, policy.Version, policy.EffectiveDate))
                .ToList(),
            new GrievanceOfficerDto(options.OfficerName, options.OfficerEmail, options.OfficerPostalAddress),
            new GrievancePeriodsDto(options.AcknowledgeWithinHours, options.ResolveWithinDays),
            new OperatorDto(company.LegalName, company.RegisteredOffice, company.CompanyNumber,
                company.CustomerCareEmail, company.CustomerCarePhone)));

    private static IResult Refusal(HttpContext context, Error error, int? retryAfterSeconds)
    {
        if (retryAfterSeconds is { } seconds) context.Response.Headers.RetryAfter = seconds.ToString();
        return Problems.ToResult(context, error);
    }
}
