using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>What removing a grievance's personal data clears; the category, dates and outcome stay (S-11).</summary>
internal static class GrievancePersonalData
{
    public const string Clear = """
        description_enc = NULL, contact_email_enc = NULL, contact_phone_enc = NULL, contact_email_hash = NULL,
        contact_phone_hash = NULL, outcome_note_enc = NULL, outcome_note_key_version = NULL,
        key_version = NULL, device_key = NULL, ip_key = NULL,
        personal_data_removed_at = @now, version = version + 1
        """;
}

/// <summary>
/// Hourly (security S-11, design §10): a decided ticket loses its personal data <see
/// cref="GrievanceOptions.PersonalDataKeptDays"/> after the decision; device and IP keys go after a day, once the
/// daily limits no longer count them; failed status lookups go after a day. Skips rows another transaction holds, so
/// it never waits on a request (CS-45).
/// </summary>
public sealed class GrievanceRetentionJob(IClock clock, GrievanceOptions options) : IJobHandler
{
    public const string JobTypeName = "support.grievance-retention";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return job.Connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE support.grievances SET {GrievancePersonalData.Clear}
            WHERE id IN (SELECT id FROM support.grievances
                         WHERE decided_at < @decidedBefore AND personal_data_removed_at IS NULL
                         FOR UPDATE SKIP LOCKED);
            -- C-5: a ticket purged at account closure and decided later got its note after the purge.
            UPDATE support.grievances SET outcome_note_enc = NULL, outcome_note_key_version = NULL,
                version = version + 1
            WHERE id IN (SELECT id FROM support.grievances
                         WHERE decided_at < @decidedBefore AND outcome_note_enc IS NOT NULL
                         FOR UPDATE SKIP LOCKED);
            UPDATE support.grievances SET device_key = NULL, ip_key = NULL
            WHERE id IN (SELECT id FROM support.grievances
                         WHERE created_at < @dayAgo AND (device_key IS NOT NULL OR ip_key IS NOT NULL)
                         FOR UPDATE SKIP LOCKED);
            DELETE FROM support.grievance_lookup_failures WHERE failed_at < @dayAgo;
            DELETE FROM support.grievance_contact_reveals WHERE revealed_at < @dayAgo;
            """, new { now, decidedBefore = now.AddDays(-options.PersonalDataKeptDays), dayAgo = now.AddDays(-1) },
            job.Transaction, cancellationToken: ct));
    }
}

/// <summary>
/// EVT-04 (ID-05.1, DB-01.4; design §10): when an account is closed, its grievances lose their personal data the way
/// the retention job removes it, and the link to the user. A redelivery is harmless.
/// </summary>
public sealed class GrievanceAccountPurge(IClock clock) : IEventConsumer
{
    public const string Name = "support.grievance-account-purge";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { IdentityEvents.AccountClosed };

    public string Queue => Jobs.DefaultQueue;

    public Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var userId = JsonSerializer.Deserialize<AccountClosedPayload>(delivery.Event.PayloadJson, PayloadJson)?.UserId
            ?? throw new InvalidOperationException($"Event {delivery.Event.Id} names no userId.");
        return delivery.Connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE support.grievances SET {GrievancePersonalData.Clear}, user_id = NULL WHERE user_id = @userId
            """, new { userId, now = clock.UtcNow }, delivery.Transaction, cancellationToken: ct));
    }
}
