namespace ItsNearby.Modules.Analytics;

/// <summary>
/// "Analytics": the contact-click endpoint's limits and the raw events' retention (ST-041; provisional).
/// </summary>
public sealed class AnalyticsOptions
{
    public const string Section = "Analytics";

    /// <summary>OD-11 provisional: raw events are kept 90 days, then their month is dropped (03 §3.9).</summary>
    public int RawEventRetentionDays { get; set; } = 90;

    public ContactClickOptions ContactClicks { get; set; } = new();

    public ClientErrorOptions ClientErrors { get; set; } = new();

    public void EnsureValid()
    {
        if (RawEventRetentionDays <= 0)
            throw new InvalidOperationException($"{Section}:RawEventRetentionDays must be greater than 0.");
        if (ContactClicks.PerUserPerMinute <= 0)
            throw new InvalidOperationException($"{Section}:ContactClicks:PerUserPerMinute must be greater than 0.");
        if (ContactClicks.MaxRankPosition <= 0)
            throw new InvalidOperationException($"{Section}:ContactClicks:MaxRankPosition must be greater than 0.");
        ClientErrors.EnsureValid();
    }
}

public sealed class ContactClickOptions
{
    /// <summary>
    /// A person doesn't tap Call 30 times a minute (03 §4.3 allows 120 writes a minute); per API replica (CS-46).
    /// </summary>
    public int PerUserPerMinute { get; set; } = 30;

    /// <summary>The deepest result a signed-in user can reach (SRCH-X4: 1,000).</summary>
    public int MaxRankPosition { get; set; } = 1000;
}
