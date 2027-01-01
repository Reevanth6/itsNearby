namespace ItsNearby.Modules.Support;

/// <summary>The body of <c>POST /v1/grievances</c> (API-70.12, ST-080 design §3).</summary>
public sealed record GrievanceRequest(
    string? Category, string? TargetType, string? TargetId, string? Description, string? ContactEmail,
    string? ContactPhone);

/// <summary>201 to <c>POST /v1/grievances</c>: the number to quote, and when an answer is due (LEG-05 c).</summary>
public sealed record GrievanceReceipt(
    string TicketNumber, string Status, DateTimeOffset AcknowledgeBy, DateTimeOffset ResolveBy);

/// <summary>The body of <c>POST /v1/grievances/status</c>: the contact stays out of URLs and logs (S-4).</summary>
public sealed record GrievanceStatusRequest(string? TicketNumber, string? Contact);

/// <summary>A ticket's status for its complainant. No description, contact or target (security S-2).</summary>
public sealed record GrievanceStatus(
    string TicketNumber, string Status, string Category, DateTimeOffset AcknowledgeBy, DateTimeOffset ResolveBy,
    string? Outcome);

/// <summary><c>GET /v1/legal/policies</c> (LEG-01, LEG-04): one source for the legal pages and the apps.</summary>
public sealed record LegalPoliciesResponse(
    IReadOnlyList<PolicyDto> Policies, GrievanceOfficerDto GrievanceOfficer, GrievancePeriodsDto GrievancePeriods,
    OperatorDto Operator);

public sealed record PolicyDto(string Type, string Version, DateOnly? EffectiveDate);

public sealed record GrievanceOfficerDto(string Name, string Email, string PostalAddress);

/// <summary>Who runs the service and how to reach them (BUG-098).</summary>
public sealed record OperatorDto(
    string LegalName, string RegisteredOffice, string CompanyNumber, string CustomerCareEmail,
    string CustomerCarePhone);

/// <summary>The periods a new ticket gets, so that no page can promise another (BUG-097, LEG-05 c).</summary>
public sealed record GrievancePeriodsDto(int AcknowledgeWithinHours, int ResolveWithinDays);

/// <summary>The grievance categories and target types the migration allows (0050).</summary>
internal static class GrievanceValues
{
    public static readonly IReadOnlySet<string> Categories =
        new HashSet<string>(StringComparer.Ordinal) { "CONTENT", "PRIVACY", "ACCOUNT", "IMPERSONATION", "OTHER" };

    public static readonly IReadOnlySet<string> TargetTypes =
        new HashSet<string>(StringComparer.Ordinal) { "BUSINESS", "BRANCH", "REVIEW", "MEDIA", "USER" };

    public static readonly IReadOnlySet<string> Statuses = new HashSet<string>(StringComparer.Ordinal)
    {
        "RECEIVED", "ACKNOWLEDGED", "IN_PROGRESS", "RESOLVED", "REJECTED"
    };

    public const string Received = "RECEIVED";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string InProgress = "IN_PROGRESS";
    public const string Resolved = "RESOLVED";
    public const string Rejected = "REJECTED";
}
