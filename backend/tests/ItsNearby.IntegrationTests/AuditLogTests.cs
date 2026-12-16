using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-090 (ARC-05.1, OPS-01.1, DB-00.14): the audit log is written in the caller's transaction and can't be changed
/// afterwards. Each test works in a transaction it rolls back, so no row or month outlives it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AuditLogTests(PostgresFixture database)
{
    private static readonly AuditLog Log = new(new UuidV7Generator());

    [Fact]
    public async Task A_write_stores_every_field_with_the_note_masked_and_the_user_agent_cut()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var entry = Entry(AuditActor.User(Guid.CreateVersion7(), "MODERATOR", [1, 2, 3], new string('a', 300))) with
        {
            BusinessId = Guid.CreateVersion7(),
            ReasonCode = "DOCUMENT_MISMATCH",
            ReasonText = "The bill names 98450 12345, not the shop",
            Diff = new { from = "IN_REVIEW", to = "APPROVED" }
        };

        await Log.WriteAsync(connection, transaction, entry, CancellationToken.None);

        var row = await connection.QuerySingleAsync<StoredRow>("""
            SELECT actor_type AS actorType, actor_id AS actorId, actor_role AS actorRole, action, category,
                   target_id AS targetId, business_id AS businessId, reason_code AS reasonCode,
                   reason_text AS reasonText, diff::text AS diff, ip_hash AS ipHash, user_agent AS userAgent,
                   correlation_id AS correlationId
            FROM admin.audit_events WHERE correlation_id = @correlationId
            """, new { entry.CorrelationId }, transaction);
        Assert.Equal(("USER", entry.Actor.Id, "MODERATOR"), (row.ActorType, row.ActorId, row.ActorRole));
        Assert.Equal((entry.Action, entry.Category, entry.TargetId, entry.BusinessId),
            (row.Action, row.Category, row.TargetId, row.BusinessId));
        Assert.Equal("The bill names [phone], not the shop", row.ReasonText);
        Assert.Equal("""{"to": "APPROVED", "from": "IN_REVIEW"}""", row.Diff);
        Assert.Equal([1, 2, 3], row.IpHash);
        Assert.Equal(AuditLog.MaxUserAgentLength, row.UserAgent!.Length);
    }

    [Fact]
    public async Task A_caller_that_rolls_back_leaves_no_row()
    {
        var entry = Entry(AuditActor.System);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
            await Log.WriteAsync(connection, transaction, entry, CancellationToken.None);

        Assert.Equal(0, await CountAsync(entry.CorrelationId));
    }

    [Theory]
    [InlineData("UPDATE admin.audit_events SET reason_code = 'X' WHERE correlation_id = @id")]
    [InlineData("DELETE FROM admin.audit_events WHERE correlation_id = @id")]
    [InlineData("TRUNCATE admin.audit_events")]
    public async Task A_row_can_not_be_changed_deleted_or_truncated_away(string change)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var entry = Entry(AuditActor.System);
        await Log.WriteAsync(connection, transaction, entry, CancellationToken.None);

        var failure = await Assert.ThrowsAsync<PostgresException>(() =>
            connection.ExecuteAsync(change, new { id = entry.CorrelationId }, transaction));

        Assert.Contains("append-only", failure.MessageText);
    }

    [Fact]
    public async Task Each_month_of_the_migration_and_of_the_job_refuses_a_truncate()
    {
        // Statement triggers are not cloned to partitions, so each month carries its own (security review ST-090).
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var inTwoYears = DateTimeOffset.UtcNow.AddYears(2);
        await MaintainAsync(connection, transaction, inTwoYears);
        var months = MonthlyPartitions.MonthsFrom(DateTimeOffset.UtcNow)
            .Concat(MonthlyPartitions.MonthsFrom(inTwoYears)).Select(AuditPartitionMaintenance.Months.NameOf);

        foreach (var month in months)
        {
            await transaction.SaveAsync("before_truncate");
            var failure = await Assert.ThrowsAsync<PostgresException>(() =>
                connection.ExecuteAsync($"TRUNCATE admin.{month}", transaction: transaction));
            Assert.Contains("append-only", failure.MessageText);
            await transaction.RollbackAsync("before_truncate");
        }
    }

    [Fact]
    public async Task With_no_month_for_now_the_write_fails_and_so_does_the_callers_action()
    {
        // No default partition (design ST-090 §2): an action can't commit without its audit row.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var current = AuditPartitionMaintenance.Months.NameOf(MonthlyPartitions.MonthsFrom(DateTimeOffset.UtcNow)[0]);
        await connection.ExecuteAsync($"ALTER TABLE admin.audit_events DETACH PARTITION admin.{current}",
            transaction: transaction);

        var failure = await Assert.ThrowsAsync<PostgresException>(() =>
            Log.WriteAsync(connection, transaction, Entry(AuditActor.System), CancellationToken.None));

        Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
    }

    [Fact]
    public async Task Maintenance_keeps_months_ahead_and_drops_those_past_three_years()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var today = MonthlyPartitions.MonthsFrom(DateTimeOffset.UtcNow).Select(AuditPartitionMaintenance.Months.NameOf)
            .ToList();
        var inTwoYears = DateTimeOffset.UtcNow.AddYears(2);

        await MaintainAsync(connection, transaction, inTwoYears);
        var kept = await MonthsAsync(connection, transaction);
        await MaintainAsync(connection, transaction, inTwoYears);
        Assert.Equal(kept, await MonthsAsync(connection, transaction));
        Assert.Superset(today.ToHashSet(), kept.ToHashSet());

        await MaintainAsync(connection, transaction, DateTimeOffset.UtcNow.AddDays(1095 + 120));
        Assert.Empty((await MonthsAsync(connection, transaction)).Intersect(today));
    }

    [Fact]
    public async Task The_security_view_shows_security_and_ownership_rows_only()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var correlationId = Guid.CreateVersion7();
        foreach (var category in new[] { AuditCategories.Security, AuditCategories.Ownership, AuditCategories.General })
            await Log.WriteAsync(connection, transaction, Entry(AuditActor.System) with
            {
                Category = category,
                CorrelationId = correlationId
            }, CancellationToken.None);

        var shown = await connection.QueryAsync<string>(
            "SELECT category FROM admin.security_audit_events WHERE correlation_id = @correlationId ORDER BY category",
            new { correlationId }, transaction);

        Assert.Equal([AuditCategories.Ownership, AuditCategories.Security], shown);
    }

    [Theory]
    [InlineData("OWNERSHIPP", "CLAIM", null)]
    [InlineData(AuditCategories.Ownership, "claim", null)]
    [InlineData(AuditCategories.Ownership, "CLAIM", "Call 98450 12345")]
    public async Task An_unknown_category_or_a_free_text_code_writes_nothing(string category, string targetType,
        string? reasonCode)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var entry = Entry(AuditActor.System) with
        {
            Category = category,
            TargetType = targetType,
            ReasonCode = reasonCode
        };

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Log.WriteAsync(connection, transaction, entry, CancellationToken.None));
    }

    private static AuditEntry Entry(AuditActor actor) => new(AuditActions.ClaimDecided, AuditCategories.Ownership,
        "CLAIM", Guid.CreateVersion7(), actor, Guid.CreateVersion7());

    private async Task<int> CountAsync(Guid correlationId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM admin.audit_events WHERE correlation_id = @correlationId", new { correlationId });
    }

    private static Task MaintainAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset now)
    {
        var clock = new TestClock();
        clock.Advance(now - clock.UtcNow);
        var job = new JobExecution(Guid.NewGuid(), AuditPartitionMaintenance.JobTypeName, "{}", 1, null, connection,
            transaction);
        return new AuditPartitionMaintenance(clock, new AdminOptions()).HandleAsync(job, CancellationToken.None);
    }

    private static async Task<List<string>> MonthsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction) =>
        (await connection.QueryAsync<string>("""
            SELECT child.relname FROM pg_inherits link
            JOIN pg_class child ON child.oid = link.inhrelid
            WHERE link.inhparent = 'admin.audit_events'::regclass ORDER BY child.relname
            """, transaction: transaction)).ToList();

    private sealed record StoredRow(string ActorType, Guid? ActorId, string? ActorRole, string Action, string Category,
        Guid? TargetId, Guid? BusinessId, string? ReasonCode, string? ReasonText, string? Diff, byte[]? IpHash,
        string? UserAgent, Guid CorrelationId);
}
