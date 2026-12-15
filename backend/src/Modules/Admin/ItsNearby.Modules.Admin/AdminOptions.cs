namespace ItsNearby.Modules.Admin;

/// <summary>The Admin module's settings (section <c>Admin</c>).</summary>
public sealed class AdminOptions
{
    public const string Section = "Admin";

    /// <summary>
    /// OD-11 provisional: audit is kept 3 years, then its month is dropped. V2 financial audit needs 8 years (R4):
    /// it will need its own rule before any FINANCIAL row is written.
    /// </summary>
    public int AuditRetentionDays { get; set; } = 1095;

    public void EnsureValid()
    {
        if (AuditRetentionDays <= 0)
            throw new InvalidOperationException($"{Section}:AuditRetentionDays must be greater than 0.");
    }
}
