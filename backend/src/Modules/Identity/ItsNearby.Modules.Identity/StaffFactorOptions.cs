namespace ItsNearby.Modules.Identity;

/// <summary>
/// The staff second factor's limits (design ST-091 §4–5, DEC-040, security review ST-091 S-2/S-3). All PROVISIONAL,
/// from "Identity:StaffFactor", checked at startup.
/// </summary>
public sealed class StaffFactorOptions
{
    public const string Section = "Identity:StaffFactor";

    /// <summary>Wrong codes that lock the factor.</summary>
    public int MaxFailedAttempts { get; set; } = 5;

    public int LockMinutes { get; set; } = 15;

    /// <summary>The lock that keeps the factor locked until a Platform Admin resets it (S-2).</summary>
    public int LocksBeforeReset { get; set; } = 3;

    /// <summary>The window locks are counted in.</summary>
    public int LockWindowHours { get; set; } = 24;

    /// <summary>A PENDING factor not confirmed in this time can't be confirmed (S-3).</summary>
    public int PendingMinutes { get; set; } = 15;

    /// <summary>How long an enrolment code stays usable (S-1).</summary>
    public int EnrolmentCodeHours { get; set; } = 24;

    /// <summary>Staff access ends this long after the TOTP verify (01 §1.3).</summary>
    public int VerifiedHours { get; set; } = 12;

    /// <summary>Staff access ends after this long without a staff request (UX-AD-01).</summary>
    public int IdleMinutes { get; set; } = 30;

    public void EnsureValid()
    {
        int[] values =
        [
            MaxFailedAttempts, LockMinutes, LocksBeforeReset, LockWindowHours, PendingMinutes, EnrolmentCodeHours,
            VerifiedHours, IdleMinutes
        ];
        if (values.Any(value => value <= 0))
            throw new InvalidOperationException($"Every {Section} setting must be positive.");
    }
}

/// <summary>identity.staff_factors.status values.</summary>
public static class StaffFactorStatuses
{
    public const string Pending = "PENDING";
    public const string Active = "ACTIVE";
    public const string Revoked = "REVOKED";
}
