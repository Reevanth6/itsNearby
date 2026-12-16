namespace ItsNearby.Modules.Support.Contracts;

/// <summary>Public contract of the Support module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class SupportEvents
{
    public const string Module = "Support";

    /// <summary>
    /// A grievance was raised (LEG-01, ST-080). Nothing consumes it yet; ST-070 tells the complainant (security
    /// ST-080 S-3: "your ticket changed", at most once a day per contact).
    /// </summary>
    public const string GrievanceReceived = "GrievanceReceived";

    /// <summary>Staff acknowledged a grievance (design §10). Nothing consumes it yet (ST-070).</summary>
    public const string GrievanceAcknowledged = "GrievanceAcknowledged";

    /// <summary>Staff resolved or rejected a grievance (design §10). Nothing consumes it yet (ST-070).</summary>
    public const string GrievanceDecided = "GrievanceDecided";
}

/// <summary>Grievance event payload: ids, number and status only, never the contact or the text (S-7).</summary>
public sealed record GrievanceEventPayload(Guid GrievanceId, string TicketNumber, string Status, string? Outcome);
