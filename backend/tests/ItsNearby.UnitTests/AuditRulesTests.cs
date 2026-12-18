using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-090: what the audit writer refuses and masks (OPS-01.1, ARC-09.1, security review ST-090 S-1, S-2).
/// </summary>
public sealed class AuditRulesTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("CLAIM_DECIDEDD", AuditCategories.Ownership)]
    [InlineData(AuditActions.ClaimDecided, "OWNERSHIPP")]
    public async Task An_unknown_action_or_category_is_refused_before_any_write(string action, string category)
    {
        var entry = new AuditEntry(action, category, "CLAIM", null, AuditActor.System, Guid.CreateVersion7());

        // No connection is touched: the check comes first.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new AuditLog(new UuidV7Generator()).WriteAsync(null!, null!, entry, CancellationToken.None));
    }

    [Fact]
    public void A_diff_naming_a_property_outside_the_allowlist_is_refused()
    {
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { status = "OPEN", phone = "x" }, WebJson));
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new[] { 1 }, WebJson));
        Assert.Equal("""{"status":"OPEN","count":2}""",
            AuditDiff.Serialise(new { status = "OPEN", count = 2 }, WebJson));
    }

    [Fact]
    public void A_diff_value_that_nests_or_holds_free_text_is_refused()
    {
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { to = new { status = "OPEN" } }, WebJson));
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { from = "98450 12345" }, WebJson));
        // OPS-01.1: a number written with ten digits is phone-shaped, whatever its sign, point or size.
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { count = 9845012345 }, WebJson));
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { count = -9845012345 }, WebJson));
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { count = 9845012345.0m }, WebJson));
        Assert.Throws<ArgumentException>(() => AuditDiff.Serialise(new { count = 1_000_000_000 }, WebJson));
        Assert.Equal("""{"count":999999999}""", AuditDiff.Serialise(new { count = 999_999_999 }, WebJson));
        Assert.Equal("""{"count":1.5}""", AuditDiff.Serialise(new { count = 1.5 }, WebJson));
        Assert.Throws<ArgumentException>(() =>
            AuditDiff.Serialise(new { evidenceIds = new[] { new[] { 1 } } }, WebJson));
        var evidenceId = Guid.CreateVersion7();
        Assert.Equal($$"""{"evidenceIds":["{{evidenceId}}"],"count":1,"status":null}""",
            AuditDiff.Serialise(new { evidenceIds = new[] { evidenceId }, count = 1, status = (string?)null },
                WebJson));
    }

    [Theory]
    [InlineData("claim", null)]
    [InlineData("CLAIM", "Call 98450 12345")]
    public async Task A_target_type_or_reason_code_that_is_not_an_upper_case_code_is_refused(string targetType,
        string? reasonCode)
    {
        var entry = new AuditEntry(AuditActions.ClaimDecided, AuditCategories.General, targetType, null,
            AuditActor.System, Guid.CreateVersion7())
        { ReasonCode = reasonCode };

        // No connection is touched: the check comes first.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new AuditLog(new UuidV7Generator()).WriteAsync(null!, null!, entry, CancellationToken.None));
    }

    [Fact]
    public void A_cut_never_splits_a_surrogate_pair()
    {
        Assert.Equal("ab", AuditLog.Cut("ab😀", 3));
        Assert.Equal("ab😀", AuditLog.Cut("ab😀c", 4));
        Assert.Null(AuditLog.Cut(null, 3));
    }

    [Theory]
    [InlineData("Seen on 12/12/2026, ref 2024-12-14 at 10:30", "Seen on 12/12/2026, ref 2024-12-14 at 10:30")]
    [InlineData("Seen 12/12/2026 10:30", "Seen [phone]")] // a colon joins digits too (ST-060 C-1)
    [InlineData("Call 98450/12345", "Call [phone]")]
    [InlineData("Call ９８４５０-１２３４５ please", "Call [phone] please")]
    [InlineData("mail meera@example.com or meera at gmail dot com", "mail [email] or [email]")]
    [InlineData("  Evidence unclear  ", "Evidence unclear")]
    public void A_note_keeps_its_words_and_loses_its_contact_details(string note, string stored) =>
        Assert.Equal(stored, AuditLog.ReasonTextOf(note));

    [Fact]
    public void An_empty_note_is_stored_as_none_and_a_long_one_is_cut()
    {
        Assert.Null(AuditLog.ReasonTextOf("   "));
        Assert.Equal(AuditLog.MaxReasonTextLength, AuditLog.ReasonTextOf(new string('a', 2000))!.Length);
    }

    [Theory]
    [InlineData(995, " 9845012345 and more text after it", "98")]
    [InlineData(996, " meera@example.com and more text after it", "meera")]
    public void A_contact_detail_across_the_cut_is_masked_and_no_token_is_left_half(int lettersBefore, string tail,
        string leaked)
    {
        // OPS-01.1: masked before the cut, so no part of it is stored; the half token is dropped, nothing more.
        var stored = AuditLog.ReasonTextOf(new string('a', lettersBefore) + tail)!;

        Assert.DoesNotContain(leaked, stored);
        Assert.DoesNotContain("[", stored);
        Assert.Equal(lettersBefore + 1, stored.Length);
    }

    [Fact]
    public void A_bracket_the_writer_typed_survives_the_cut()
    {
        var stored = AuditLog.ReasonTextOf("[urgent " + new string('a', 1200))!;

        Assert.Equal(AuditLog.MaxReasonTextLength, stored.Length);
        Assert.StartsWith("[urgent", stored);
    }

    [Fact]
    public void A_job_on_a_users_request_names_that_user_and_scheduled_work_names_none()
    {
        var userId = Guid.CreateVersion7();

        var onRequest = AuditActor.Service(userId);

        Assert.Equal((AuditActor.ServiceType, userId), (onRequest.Type, onRequest.Id));
        Assert.Equal((AuditActor.SystemType, (Guid?)null), (AuditActor.System.Type, AuditActor.System.Id));
        Assert.Equal(AuditActor.UserType, AuditActor.User(userId, null, null, null).Type);
    }

    [Fact]
    public void The_retention_must_be_positive_and_defaults_to_three_years()
    {
        Assert.Equal(1095, new AdminOptions().AuditRetentionDays);
        Assert.Throws<InvalidOperationException>(() => new AdminOptions { AuditRetentionDays = 0 }.EnsureValid());
    }

    [Theory]
    [InlineData("Admin", "audit_events")]
    [InlineData("admin", "audit_events; DROP")]
    [InlineData("admin", "a_table_name_long_enough_that_its_month_constraint_overflows")]
    public void A_partitioned_table_name_that_could_not_be_used_in_ddl_is_refused(string schema, string table) =>
        Assert.Throws<ArgumentException>(() => new MonthlyPartitions(schema, table));

    [Fact]
    public void The_worker_registers_the_writer_and_the_daily_month_job()
    {
        var services = new ServiceCollection().AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton<IClock, SystemClock>();
        AdminModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        Assert.IsType<AuditLog>(provider.GetRequiredService<IAuditLog>());
        Assert.Contains(provider.GetServices<RecurringJob>(), job => job == AuditPartitionMaintenance.Schedule);
        Assert.Contains(provider.GetServices<IJobHandler>(),
            job => job.JobType == AuditPartitionMaintenance.JobTypeName);
    }
}
