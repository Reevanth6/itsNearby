using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Npgsql;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-116 (DEC-099 item 2; design §3, §4): a claim that was started and never sent in is closed 90 days later. Its note
/// goes with it and its papers with the next daily run, and its page says the date from the start.
/// </summary>
public sealed partial class ClaimRetentionTests
{
    [Fact]
    public async Task A_claim_never_sent_in_is_closed_after_90_days_and_its_words_and_papers_go()
    {
        await using var host = new ProviderApiTestHost(database);
        var late = await DraftWithAPaperAsync(host, TimeSpan.FromDays(91));
        var inTime = await DraftWithAPaperAsync(host, TimeSpan.FromDays(89));

        await RunExpiryAsync();
        var wordsAfterTheClosing = await WordsLeftAsync(late.ClaimId);
        await RunRetentionAsync();

        Assert.Equal(0, wordsAfterTheClosing);
        Assert.Equal(("EXPIRED", "DRAFT"), (await StatusAsync(late.ClaimId), await StatusAsync(inTime.ClaimId)));
        Assert.Equal(1, await WordsLeftAsync(inTime.ClaimId));
        Assert.NotNull(await PurgedAtAsync(late.PaperId));
        Assert.Null(await PurgedAtAsync(inTime.PaperId));
        Assert.Single(await PurgedFilesAsync(await ClaimantOfAsync(late.ClaimId.ToString()))); // Media deletes the file
        Assert.Equal("NOT_SENT DRAFT", await ScalarAsync<string>("""
            SELECT reason_code || ' ' || from_status FROM provider.claim_status_history
            WHERE claim_id = @id AND to_status = 'EXPIRED'
            """, late.ClaimId));
        Assert.Equal("CLAIM_EXPIRED OWNERSHIP SYSTEM", (await AuditAboutAsync(late.ClaimId))[^1]);
        // The person can start again.
        var again = await host.ClaimAsync(late.Claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task A_claim_is_not_closed_before_the_last_day_its_page_names_is_over_in_India()
    {
        // Security review ST-116 C-1: the page says "Submit it by 18 Mar", so all of the 18th is the person's.
        await using var host = new ProviderApiTestHost(database);
        var lastDayIsToday = await DraftWithAPaperAsync(host, TimeSpan.Zero);
        var lastDayWasYesterday = await DraftWithAPaperAsync(host, TimeSpan.Zero);
        const string startOfToday =
            "(date_trunc('day', now() AT TIME ZONE 'Asia/Kolkata') - interval '90 days') AT TIME ZONE 'Asia/Kolkata'";
        await ExecuteAsync($"UPDATE provider.claims SET created_at = {startOfToday} WHERE id = @id",
            lastDayIsToday.ClaimId);
        await ExecuteAsync(
            $"UPDATE provider.claims SET created_at = {startOfToday} - interval '1 second' WHERE id = @id",
            lastDayWasYesterday.ClaimId);

        await RunExpiryAsync();

        Assert.Equal(("DRAFT", "EXPIRED"),
            (await StatusAsync(lastDayIsToday.ClaimId), await StatusAsync(lastDayWasYesterday.ClaimId)));
    }

    [Fact]
    public async Task A_claim_withdrawn_before_it_was_sent_in_loses_its_words_at_once_and_its_papers_that_day()
    {
        // DEC-100: else withdrawing would keep for a year what forgetting deletes after 90 days.
        await using var host = new ProviderApiTestHost(database);
        var draft = await DraftWithAPaperAsync(host, TimeSpan.FromDays(1));

        var withdrawn = await host.PostAsync($"/v1/provider/claims/{draft.ClaimId}/withdraw", draft.Claimant);
        var wordsLeft = await WordsLeftAsync(draft.ClaimId);
        await RunRetentionAsync();

        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);
        Assert.Equal((0, "WITHDRAWN"), (wordsLeft, await StatusAsync(draft.ClaimId)));
        Assert.NotNull(await PurgedAtAsync(draft.PaperId));
        Assert.Single(await PurgedFilesAsync(await ClaimantOfAsync(draft.ClaimId.ToString())));
        Assert.Equal(["CLAIM_CREATED OWNERSHIP USER", "CLAIM_WITHDRAWN OWNERSHIP USER"],
            await AuditAboutAsync(draft.ClaimId));
    }

    [Fact]
    public async Task A_drafts_page_says_until_when_it_can_be_sent_in()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var path = $"/v1/provider/claims/{claimId}";

        var draft = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, path, claimant));
        await ReadyAndSubmitAsync(host, claimant, claimId);
        var sent = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, path, claimant));

        Assert.Equal(draft.GetProperty("createdAt").GetDateTimeOffset().AddDays(90),
            draft.GetProperty("submitBy").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, sent.GetProperty("submitBy").ValueKind);
    }

    [Fact]
    public async Task A_submit_that_meets_the_expiry_is_refused()
    {
        // Design §8, CS-48: both lock the claim's row, and the expiry has it.
        await using var host = new ProviderApiTestHost(database);
        var draft = await DraftWithAPaperAsync(host, TimeSpan.FromDays(91));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var expiring = await connection.BeginTransactionAsync();
        await RunExpiryAsync(connection, expiring);

        var submit = host.PostAsync($"/v1/provider/claims/{draft.ClaimId}/submit", draft.Claimant);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, connection.ProcessID, waiting: 1));
        await expiring.CommitAsync();

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(await submit));
        Assert.Equal("EXPIRED", await StatusAsync(draft.ClaimId));
    }

    [Fact]
    public async Task An_expiry_that_meets_a_submit_waits_for_nobody_and_leaves_the_claim()
    {
        await using var host = new ProviderApiTestHost(database);
        var draft = await DraftWithAPaperAsync(host, TimeSpan.FromDays(91));
        await using var other = await database.DataSource.OpenConnectionAsync();
        await using var sending = await other.BeginTransactionAsync();
        await other.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @ClaimId FOR UPDATE", new { draft.ClaimId },
            sending);

        await RunExpiryAsync().WaitAsync(RunLimit);

        Assert.Equal("DRAFT", await StatusAsync(draft.ClaimId));
    }

    [Theory]
    [InlineData("EXPIRED", true, false)] // a case says that staff had it, whatever submitted_at says
    [InlineData("EXPIRED", false, true)] // and so does submitted_at, whatever became of the case
    [InlineData("WITHDRAWN", true, false)]
    [InlineData("WITHDRAWN", false, true)] // DEC-035: a year, once it was sent in
    [InlineData("REJECTED", false, false)]
    [InlineData("APPROVED", false, false)]
    public async Task Only_a_claim_that_closed_unsent_loses_its_papers_at_once(string status, bool hasCase,
        bool wasSubmitted)
    {
        // Security review ST-116 S-8, C-8: a row put in by hand, or half of one.
        await using var host = new ProviderApiTestHost(database);
        var claim = await DraftWithAPaperAsync(host, TimeSpan.FromDays(10));
        if (hasCase)
            await ExecuteAsync("""
                INSERT INTO provider.verification_cases (id, claim_id, sla_due_at)
                VALUES (gen_random_uuid(), @id, now())
                """, claim.ClaimId);
        if (wasSubmitted)
            await ExecuteAsync("UPDATE provider.claims SET submitted_at = now() WHERE id = @id", claim.ClaimId);
        await ExecuteAsync($"UPDATE provider.claims SET status = '{status}' WHERE id = @id", claim.ClaimId);

        await RunRetentionAsync();

        Assert.Null(await PurgedAtAsync(claim.PaperId));
        Assert.Equal(1, await WordsLeftAsync(claim.ClaimId));
        Assert.True(await RetentionUntilAsync(claim.PaperId) > DateTime.UtcNow.AddDays(364));
    }

    [Fact]
    public async Task The_drafts_gauge_tells_how_long_ago_the_oldest_should_have_been_closed()
    {
        await using var host = new ProviderApiTestHost(database);
        await DraftWithAPaperAsync(host, TimeSpan.FromDays(89));
        var none = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestLateDraftSeconds];
        await DraftWithAPaperAsync(host, TimeSpan.FromDays(93));

        var late = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestLateDraftSeconds];
        // Its last day was 3 days ago in India, so it is late since the midnight after: 2 days and today's hours.
        var expected = (TimeSpan.FromDays(2) + DateTime.UtcNow.AddHours(5.5).TimeOfDay).TotalSeconds;
        await RunExpiryAsync();

        Assert.Equal(0, none);
        Assert.InRange(late, expected - 60, expected + 60);
        Assert.Equal(0, (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestLateDraftSeconds]);
    }

    [Fact]
    public void The_alert_and_its_check_name_every_gauge_of_the_retention()
    {
        // BUG-044: observability-check.sh fires the rule with each of them alone.
        var infra = Path.Combine(PostgresFixture.MigrationsDirectory, "..", "..");
        var rules = File.ReadAllText(Path.Combine(infra, "observability", "alerting", "rules.yaml"));
        var cases = File.ReadAllText(Path.Combine(infra, "scripts", "alert_rule_cases.py"));

        Assert.All(new ClaimEvidenceRetentionGauge(new ClaimReviewOptions()).Gauges, gauge =>
        {
            Assert.Contains(gauge.Name, rules);
            Assert.Contains($"\"{gauge.Name}\"", cases);
        });
    }

    private sealed record DraftClaim(Guid ClaimId, Guid PaperId, string Claimant);

    /// <summary>A claim with a note and one paper, started some time ago and never sent in, by a new person.</summary>
    private async Task<DraftClaim> DraftWithAPaperAsync(ProviderApiTestHost host, TimeSpan ago)
    {
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var attached = await AttachRawAsync(host, claimant, claimId,
            Guid.Parse(await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf")));
        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE provider.claims SET note = 'My shop', created_at = now() - @ago WHERE id = @id",
            new { ago, id = Guid.Parse(claimId) });
        return new DraftClaim(Guid.Parse(claimId),
            (await ProviderApiTestHost.JsonAsync(attached)).GetProperty("id").GetGuid(), claimant);
    }

    private Task<string?> StatusAsync(Guid claimId) =>
        ScalarAsync<string>("SELECT status FROM provider.claims WHERE id = @id", claimId);

    private async Task RunExpiryAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await RunExpiryAsync(connection, transaction);
        await transaction.CommitAsync();
    }

    private static Task RunExpiryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        var job = new ClaimExpiryJob(new UuidV7Generator(), new ClaimReviewOptions(), TestAudit.Log);
        return job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);
    }
}
