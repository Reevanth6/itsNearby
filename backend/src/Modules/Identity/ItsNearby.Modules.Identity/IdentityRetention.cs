using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// 05 §4 retention of Identity's security records ("Identity:Retention", provisional per OD-11): OTP challenges 24 h,
/// sessions 30 days after their refresh expiry. The send limits (DB-01.1) look back at most
/// <see cref="OtpLimits.LongestLookback"/>, so purging older challenges never changes them. The DEC-005 send-failure
/// pause reads the phone's latest challenges with no time window: a failure older than 24 h no longer counts towards
/// it once purged (recorded in DEC-005). The 90-day session cap (ID-X1) doesn't depend on purged rows either: every
/// session row stores when its family signed in (BUG-014).
/// </summary>
public sealed class IdentityRetentionOptions
{
    public const string Section = "Identity:Retention";

    public int OtpChallengeHours { get; set; } = 24;
    public int SessionDaysAfterExpiry { get; set; } = 30;

    /// <summary>ST-081: staff look-ups of people; at least the hour their limit counts.</summary>
    public int StaffLookupHours { get; set; } = 24;

    public void EnsureValid()
    {
        if (TimeSpan.FromHours(OtpChallengeHours) < OtpLimits.LongestLookback)
            throw new InvalidOperationException(
                $"{Section}:OtpChallengeHours must cover the send limits' look-back "
                + $"({OtpLimits.LongestLookback.TotalHours} h): they count the challenges in it.");
        if (SessionDaysAfterExpiry <= 0)
            throw new InvalidOperationException($"{Section}:SessionDaysAfterExpiry must be greater than 0.");
        if (TimeSpan.FromHours(StaffLookupHours) < StaffUserLookupOptions.Window)
            throw new InvalidOperationException(
                $"{Section}:StaffLookupHours must cover the look-up limit's window: it counts the rows in it.");
    }
}

/// <summary>
/// ARC-04.8 hourly purge of Identity's security records (ST-017). In foreign-key order: expired step-up grants (a
/// grant lives 5 minutes, so none still points at a purged code), sign-in codes past their retention, grants of
/// purged sessions, the sessions, export files past their window (a safety net if their own cleanup job died), and
/// staff enrolment codes once used or expired (ST-091; the audit row keeps that one was issued), and
/// staff look-ups of people after a day (ST-081: they count the hour's limit; the audit row stays).
/// </summary>
public sealed class IdentityRetentionCleanup(IClock clock, IdentityRetentionOptions options) : IJobHandler
{
    public const string JobTypeName = "identity.retention-cleanup";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM identity.step_up_grants WHERE expires_at < @now;
            DELETE FROM identity.otp_challenges WHERE created_at < @codesBefore;
            DELETE FROM identity.step_up_grants g USING identity.sessions s
              WHERE g.session_id = s.id AND s.refresh_expires_at < @sessionsBefore;
            DELETE FROM identity.sessions WHERE refresh_expires_at < @sessionsBefore;
            DELETE FROM identity.data_exports WHERE expires_at <= @now;
            DELETE FROM identity.staff_enrolment_codes WHERE expires_at <= @now OR used_at IS NOT NULL;
            DELETE FROM identity.staff_user_lookups WHERE looked_up_at < @lookupsBefore;
            """, new
        {
            now, lookupsBefore = now.AddHours(-options.StaffLookupHours),
            codesBefore = now.AddHours(-options.OtpChallengeHours),
            sessionsBefore = now.AddDays(-options.SessionDaysAfterExpiry)
        }, job.Transaction, cancellationToken: ct));
    }
}
