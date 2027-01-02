namespace ItsNearby.Modules.Support;

/// <summary>
/// Grievance rules ("Support:Grievances"; LEG-01, LEG-05 c, ST-080 design §10). Every value is a provisional build
/// default, so it lives in config and is checked at startup.
/// </summary>
public sealed class GrievanceOptions
{
    public const string Section = "Support:Grievances";

    /// <summary>LEG-05 c: acknowledged within 24 hours, resolved within 7 days (BUG-097; the lawyer confirms).</summary>
    public int AcknowledgeWithinHours { get; set; } = 24;
    public int ResolveWithinDays { get; set; } = 7;

    /// <summary>Design §10: grievances a day per guest device, per guest IP and per signed-in account.</summary>
    public int GuestPerDevicePerDay { get; set; } = 3;
    public int GuestPerIpPerDay { get; set; } = 3;
    public int PerUserPerDay { get; set; } = 10;

    /// <summary>Design §10: all guests together, an hour; reaching it is logged for an alert.</summary>
    public int GuestPerHourTotal { get; set; } = 200;

    /// <summary>Security S-2: failed status lookups an hour, per ticket, per IP and per contact.</summary>
    public int LookupFailuresPerTicketPerHour { get; set; } = 5;
    public int LookupFailuresPerIpPerHour { get; set; } = 20;
    public int LookupFailuresPerContactPerHour { get; set; } = 10;

    /// <summary>Design §10, as for evidence views: contact reveals an hour per staff member.</summary>
    public int ContactRevealsPerStaffPerHour { get; set; } = 20;

    /// <summary>Security S-11: a decided ticket keeps its personal data this long.</summary>
    public int PersonalDataKeptDays { get; set; } = 365;

    /// <summary>LEG-01: the Grievance Officer the legal pages publish. Placeholders until legal names one.</summary>
    public string OfficerName { get; set; } = "To be appointed";
    public string OfficerEmail { get; set; } = "grievance@itsnearby.example";
    public string OfficerPostalAddress { get; set; } = "Address to be added";

    internal IEnumerable<(string Setting, string Value)> Published() =>
    [
        ($"{Section}:{nameof(OfficerName)}", OfficerName),
        ($"{Section}:{nameof(OfficerEmail)}", OfficerEmail),
        ($"{Section}:{nameof(OfficerPostalAddress)}", OfficerPostalAddress)
    ];

    public void EnsureValid()
    {
        var values = new Dictionary<string, int>
        {
            [nameof(AcknowledgeWithinHours)] = AcknowledgeWithinHours,
            [nameof(ResolveWithinDays)] = ResolveWithinDays,
            [nameof(GuestPerDevicePerDay)] = GuestPerDevicePerDay,
            [nameof(GuestPerIpPerDay)] = GuestPerIpPerDay,
            [nameof(PerUserPerDay)] = PerUserPerDay,
            [nameof(GuestPerHourTotal)] = GuestPerHourTotal,
            [nameof(LookupFailuresPerTicketPerHour)] = LookupFailuresPerTicketPerHour,
            [nameof(LookupFailuresPerIpPerHour)] = LookupFailuresPerIpPerHour,
            [nameof(LookupFailuresPerContactPerHour)] = LookupFailuresPerContactPerHour,
            [nameof(PersonalDataKeptDays)] = PersonalDataKeptDays,
            [nameof(ContactRevealsPerStaffPerHour)] = ContactRevealsPerStaffPerHour
        };
        foreach (var (name, value) in values.Where(entry => entry.Value <= 0))
            throw new InvalidOperationException($"{Section}:{name} must be greater than 0 (was {value}).");
    }
}
