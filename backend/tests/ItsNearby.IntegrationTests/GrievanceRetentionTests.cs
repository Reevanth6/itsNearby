using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Support;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-080 in the worker (security S-11, design §10): a decided grievance loses its personal data a year after the
/// decision, guest keys and failed lookups go after a day, and a closed account's grievances lose theirs (EVT-04).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class GrievanceRetentionTests(PostgresFixture database)
{
    private static readonly JsonSerializerOptions OutboxJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task A_ticket_decided_a_year_ago_keeps_only_its_category_dates_and_outcome()
    {
        var now = DateTimeOffset.UtcNow;
        var old = await SeedAsync(createdAt: now.AddDays(-400), decidedAt: now.AddDays(-366));
        var recent = await SeedAsync(createdAt: now.AddDays(-30), decidedAt: now.AddDays(-20));
        var open = await SeedAsync(createdAt: now.AddDays(-2), decidedAt: null);

        await RunJobAsync(now);

        Assert.Equal((true, false, false), await StateOfAsync(old));
        Assert.Equal((false, true, false), await StateOfAsync(recent));
        Assert.Equal((false, true, false), await StateOfAsync(open)); // older than a day: guest keys gone
    }

    [Fact]
    public async Task A_note_written_after_the_purge_still_goes_a_year_after_the_decision()
    {
        // Security C-5: account closure purged the ticket while open; a decision then stored its note.
        var now = DateTimeOffset.UtcNow;
        var purgedLongAgo = await SeedAsync(createdAt: now.AddDays(-400), decidedAt: now.AddDays(-366));
        var purgedRecently = await SeedAsync(createdAt: now.AddDays(-30), decidedAt: now.AddDays(-20));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE support.grievances SET description_enc = NULL, contact_email_enc = NULL,
                contact_email_hash = NULL, key_version = NULL, personal_data_removed_at = created_at,
                outcome_note_enc = '', outcome_note_key_version = 1
            WHERE id = ANY(@ids)
            """, new { ids = new[] { purgedLongAgo, purgedRecently } });
        // A reveal a day old no longer counts towards the hourly limit (architect review of slice 2).
        await connection.ExecuteAsync("""
            INSERT INTO support.grievance_contact_reveals (id, grievance_id, staff_user_id, revealed_at)
            VALUES (@old, @purgedRecently, @staff, @dayAndMore), (@fresh, @purgedRecently, @staff, @now)
            """, new
        {
            old = Guid.CreateVersion7(), fresh = Guid.CreateVersion7(), purgedRecently,
            staff = Guid.CreateVersion7(), dayAndMore = now.AddHours(-25), now
        });

        await RunJobAsync(now);

        var notes = (await connection.QueryAsync<Guid>(
            "SELECT id FROM support.grievances WHERE id = ANY(@ids) AND outcome_note_enc IS NOT NULL",
            new { ids = new[] { purgedLongAgo, purgedRecently } })).ToList();
        Assert.Equal([purgedRecently], notes);
        Assert.Equal(1, await connection.QuerySingleAsync<int>(
            "SELECT count(*) FROM support.grievance_contact_reveals WHERE grievance_id = @purgedRecently",
            new { purgedRecently }));
    }

    [Fact]
    public async Task A_closed_accounts_grievances_lose_their_personal_data_and_their_user()
    {
        var userId = Guid.CreateVersion7();
        var theirs = await SeedAsync(DateTimeOffset.UtcNow, decidedAt: null, userId);
        var someoneElses = await SeedAsync(DateTimeOffset.UtcNow, decidedAt: null, Guid.CreateVersion7());
        var closed = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountClosed, 1, "User", userId,
            DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, userId,
            JsonSerializer.Serialize(new AccountClosedPayload(userId, Guid.CreateVersion7()), OutboxJson));

        await DeliverAsync(closed);
        await DeliverAsync(closed); // a redelivery is harmless

        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Null(await connection.QuerySingleAsync<Guid?>(
            "SELECT user_id FROM support.grievances WHERE id = @theirs", new { theirs }));
        Assert.True((await StateOfAsync(theirs)).IsRemoved);
        Assert.False((await StateOfAsync(someoneElses)).IsRemoved);
    }

    [Fact]
    public async Task An_event_without_a_user_is_refused_so_it_is_retried_and_then_dead_lettered()
    {
        var malformed = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountClosed, 1, "User",
            Guid.CreateVersion7(), DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, null, "null");

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => DeliverAsync(malformed));

        Assert.Equal($"Event {malformed.Id} names no userId.", refusal.Message);
    }

    [Fact]
    public void The_worker_gets_the_hourly_retention_job_and_the_account_purge()
    {
        var services = new ServiceCollection().AddSingleton<IClock>(new SystemClock());

        SupportModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var consumer = Assert.IsType<GrievanceAccountPurge>(Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal([IdentityEvents.AccountClosed], consumer.EventTypes);
        Assert.Equal(Jobs.DefaultQueue, consumer.Queue);
        Assert.Equal(["event.support.grievance-account-purge", "support.grievance-retention"],
            provider.GetServices<IJobHandler>().Select(handler => handler.JobType).Order(StringComparer.Ordinal));
        Assert.Equal(TimeSpan.FromHours(1), Assert.Single(provider.GetServices<RecurringJob>()).Interval);
    }

    private async Task<Guid> SeedAsync(DateTimeOffset createdAt, DateTimeOffset? decidedAt, Guid? userId = null)
    {
        var id = Guid.CreateVersion7();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO support.grievances (id, ticket_number, category, description_enc, contact_email_enc,
                contact_email_hash, key_version, user_id, device_key, ip_key, status, acknowledge_by, resolve_by,
                decided_at, reason_code, created_at)
            VALUES (@id, @ticket, 'PRIVACY', '\x01', '\x02', '\x03', 1, @userId, '\x04', '\x05', @status,
                @createdAt, @createdAt, @decidedAt, @reason, @createdAt)
            """, new
        {
            id, ticket = "GRV-" + Convert.ToHexString(id.ToByteArray()[^4..]).Replace('0', 'Z').Replace('1', 'Y'),
            userId, status = decidedAt is null ? "RECEIVED" : "RESOLVED", createdAt, decidedAt,
            reason = decidedAt is null ? null : "CONTENT_REMOVED"
        });
        return id;
    }

    /// <summary>(personal data removed, description kept, guest keys kept).</summary>
    private async Task<(bool IsRemoved, bool HasDescription, bool HasGuestKeys)> StateOfAsync(Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(bool, bool, bool)>("""
            SELECT personal_data_removed_at IS NOT NULL, description_enc IS NOT NULL, device_key IS NOT NULL
            FROM support.grievances WHERE id = @id
            """, new { id });
    }

    private async Task RunJobAsync(DateTimeOffset now)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var job = new GrievanceRetentionJob(new FixedClock(now), new GrievanceOptions());
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task DeliverAsync(IntegrationEvent closed)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new GrievanceAccountPurge(new SystemClock()).HandleAsync(
            new EventDelivery(closed, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
