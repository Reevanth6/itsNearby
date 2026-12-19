using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.15 POST: the new operational status, its reason code, and an optional reopening date.</summary>
public sealed record SetOperationalStatusRequest(string? Status, string? ReasonCode, string? ReopensOn);

/// <summary>A checked change.</summary>
public sealed record OperationalStatusChange(string Status, string ReasonCode, DateOnly? ReopensOn);

/// <summary>API-40.15's answer, with the business's new version (also the ETag).</summary>
public sealed record BusinessOperationalStatusDto(Guid BusinessId, string OperationalStatus, string ReasonCode,
    DateOnly? ReopensOn, int Version);

/// <summary>
/// API-40.15's request checks (ST-053 design §14; DEC-054 item 3; security review ST-053 S-7): an owner may set
/// ACTIVE, TEMPORARILY_CLOSED or PERMANENTLY_CLOSED (SUSPENDED is staff-only, 400), each with a reason code from its
/// own list, never free text (the codes are migration 0057's <c>ck_business_operational_reason</c>). A reopening date
/// goes only with a temporary closure, today or later in Asia/Kolkata; it is shown, never acted on.
/// </summary>
public static class OperationalStatusRules
{
    /// <summary>The reason codes each status the owner may choose takes.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> ReasonCodesByStatus =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [OperationalStatuses.Active] = ["REOPENED"],
            [OperationalStatuses.TemporarilyClosed] = ["RENOVATION", "HOLIDAY", "SEASONAL", "PERSONAL", "OTHER"],
            [OperationalStatuses.PermanentlyClosed] = ["CLOSED_BY_OWNER", "MOVED", "OTHER"]
        };

    public static Result<OperationalStatusChange> Check(SetOperationalStatusRequest request, DateOnly today)
    {
        if (request.Status is null || !ReasonCodesByStatus.TryGetValue(request.Status, out var reasonCodes))
            return Fail("status", "status must be ACTIVE, TEMPORARILY_CLOSED or PERMANENTLY_CLOSED.");
        if (request.ReasonCode is null || !reasonCodes.Contains(request.ReasonCode))
            return Fail("reasonCode", $"reasonCode must be one of {string.Join(", ", reasonCodes)}.");
        if (request.ReopensOn is null)
            return Result<OperationalStatusChange>.Ok(new(request.Status, request.ReasonCode, null));
        if (request.Status != OperationalStatuses.TemporarilyClosed)
            return Fail("reopensOn", "Only a temporary closure has a reopening date.");
        return SpecialHoursRules.DateOf(request.ReopensOn) is { } reopensOn && reopensOn >= today
            ? Result<OperationalStatusChange>.Ok(new(request.Status, request.ReasonCode, reopensOn))
            : Fail("reopensOn", "reopensOn is a date, today or later, as 2027-01-15.");
    }

    private static Result<OperationalStatusChange> Fail(string field, string message) =>
        Result<OperationalStatusChange>.Fail(ProviderErrors.Validation(message) with
        {
            Errors = [new FieldError(field, "invalid", message)]
        });
}
