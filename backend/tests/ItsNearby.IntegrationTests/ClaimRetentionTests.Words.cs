using System.Data.Common;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-116 (DEC-099, AC-ID-05.a; design §3, §5, §6): a claim's words go when its papers go, everywhere they are, and
/// nothing else can take them away sooner.
/// </summary>
public sealed partial class ClaimRetentionTests
{
    /// <summary>What a closed claim of <see cref="SeedClosedClaimAsync"/> holds: every kind of words, once.</summary>
    private const int WordsOfAClaim = 6;

    private const string WordsDeletedAtSql = "SELECT words_deleted_at FROM provider.claims WHERE id = @id";

    [Theory]
    [InlineData("REJECTED", 365)]
    [InlineData("WITHDRAWN", 365)]
    [InlineData("EXPIRED", 365)]
    [InlineData("APPROVED", 1095)]
    [InlineData("REVOKED", 1095)]
    public async Task A_closed_claims_words_stay_for_its_time_and_not_a_day_longer(string status, int days)
    {
        var yesterday = await SeedClosedClaimAsync(status, TimeSpan.FromDays(days + 1));
        var tomorrow = await SeedClosedClaimAsync(status, TimeSpan.FromDays(days - 1));

        await RunRetentionAsync();

        Assert.Equal((0, WordsOfAClaim), (await WordsLeftAsync(yesterday), await WordsLeftAsync(tomorrow)));
        Assert.NotNull(await ScalarAsync<DateTime?>(WordsDeletedAtSql, yesterday));
        Assert.Null(await ScalarAsync<DateTime?>(WordsDeletedAtSql, tomorrow));
        Assert.Equal(["CLAIM_WORDS_DELETED PRIVACY SYSTEM"], await AuditAboutAsync(yesterday));
        Assert.Empty(await AuditAboutAsync(tomorrow));
        Assert.Empty(_retentionLog.Entries); // whoever has nothing due gets no turn, so nobody is told as busy
        // The record stays: the claim's result, the reply, the appeal (one per rejection) and that staff wrote a note.
        Assert.Equal(4, await ScalarAsync<int>("""
            SELECT (SELECT count(*) FROM provider.claims WHERE id = @id AND decision_reason_code IS NOT NULL)
                 + (SELECT count(*) FROM provider.claim_responses WHERE claim_id = @id)
                 + (SELECT count(*) FROM provider.claim_appeals WHERE claim_id = @id AND status = 'DENIED')
                 + (SELECT count(*) FROM provider.verification_case_notes staffs
                    JOIN provider.verification_cases review ON review.id = staffs.case_id WHERE review.claim_id = @id)
            """, yesterday));
    }

    [Fact]
    public async Task The_words_and_the_papers_of_a_claim_go_in_one_run()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        await ExecuteAsync("UPDATE provider.claims SET note = 'I run it with my brother' WHERE id = @id",
            Guid.Parse(claim.ClaimId));

        await RunRetentionAsync();

        Assert.NotNull(await PurgedAtAsync(claim.EvidenceId));
        Assert.Equal(0, await WordsLeftAsync(Guid.Parse(claim.ClaimId)));
    }

    [Fact]
    public async Task A_claimants_other_claim_keeps_its_papers_and_words_until_its_own_time()
    {
        // The turn is the claimant's, for what is due: their claim turned down last week isn't.
        await using var host = new ProviderApiTestHost(database);
        var due = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        var recent = await ClaimOfAsync(host, due.AccessToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        await ReadyAndSubmitAsync(host, due.AccessToken, recent);
        await MoveAsync(recent, "REJECTED", TimeSpan.FromDays(7));
        await ExecuteAsync("UPDATE provider.claims SET note = 'My other shop' WHERE id = @id", Guid.Parse(recent));

        await RunRetentionAsync();

        Assert.NotNull(await PurgedAtAsync(due.EvidenceId));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(purged_at) FROM provider.claim_evidence WHERE claim_id = @id", Guid.Parse(recent)));
        Assert.Equal(1, await WordsLeftAsync(Guid.Parse(recent)));
    }

    [Fact]
    public async Task No_copy_of_a_claims_words_is_left_anywhere_once_they_are_deleted()
    {
        // Security review ST-116 S-11: every table is searched for a word that was in each note, so a copy that nobody
        // listed (an audit row, an event, a job) fails this test.
        const string marker = "zqxwordmarker";
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClaimWithWordsEverywhereAsync(host, marker);
        var before = await TablesHoldingAsync(marker);
        await AgeAsync(claim, TimeSpan.FromDays(366));

        await RunRetentionAsync();
        // The answers kept for a repeated request (Idempotency-Key) go after 24 hours: RetentionTests.
        await ExecuteAsync("DELETE FROM platform.idempotency_keys WHERE response_body::text LIKE '%zqxwordmarker%'",
            claim);

        Assert.Equal(["platform.idempotency_keys", "provider.claim_appeals", "provider.claim_responses",
            "provider.claims", "provider.verification_case_notes"], before);
        Assert.Empty(await TablesHoldingAsync(marker));
    }

    [Fact]
    public async Task A_claim_closed_again_after_its_words_went_loses_its_new_words_too()
    {
        // Nothing revokes a claim yet (SM-02 allows it): its message would come 3 years after the approval.
        var claim = await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(1096));
        await RunRetentionAsync();
        await ExecuteAsync("""
            UPDATE provider.claims SET status = 'REVOKED', decision_note = 'The licence was withdrawn' WHERE id = @id
            """, claim);

        await RunRetentionAsync();
        var afterTheRevocation = await WordsLeftAsync(claim);
        await ExecuteAsync("""
            UPDATE provider.claims SET closed_at = now() - interval '1096 days',
              words_deleted_at = now() - interval '1097 days' WHERE id = @id
            """, claim);
        await RunRetentionAsync();

        Assert.Equal((1, 0), (afterTheRevocation, await WordsLeftAsync(claim)));
    }

    [Fact]
    public async Task A_closing_that_waited_for_the_deletion_is_dated_after_it()
    {
        // Security review ST-116 C-9: its transaction began before the deletion it waited for, so its now() is earlier.
        // Dated by that, its new message would read as deleted, and stay for good.
        var claim = await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(400));
        await ExecuteAsync("UPDATE provider.claims SET words_deleted_at = now() + interval '1 minute' WHERE id = @id",
            claim);

        await ExecuteAsync("UPDATE provider.claims SET status = 'REVOKED' WHERE id = @id", claim);

        Assert.True(await ScalarAsync<bool>("SELECT closed_at > words_deleted_at FROM provider.claims WHERE id = @id",
            claim));
    }

    [Fact]
    public async Task A_reopened_claim_keeps_its_words()
    {
        var claim = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(366));
        await ExecuteAsync("UPDATE provider.claims SET status = 'APPEALED' WHERE id = @id", claim);

        await RunRetentionAsync();

        Assert.Equal(WordsOfAClaim, await WordsLeftAsync(claim));
        Assert.Null(await ScalarAsync<DateTime?>("SELECT closed_at FROM provider.claims WHERE id = @id", claim));
    }

    [Fact]
    public async Task A_claim_row_another_transaction_holds_is_left_for_the_next_run()
    {
        // BUG-022, CS-45: a reply or an assignment locks the claim's row without the claimant lock. The job doesn't
        // wait.
        var claim = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(366));
        await using var other = await database.DataSource.OpenConnectionAsync();
        await using var held = await other.BeginTransactionAsync();
        await other.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @claim FOR UPDATE", new { claim }, held);

        await RunRetentionAsync();
        var whileHeld = await WordsLeftAsync(claim);
        await held.RollbackAsync();
        await RunRetentionAsync();

        Assert.Equal((WordsOfAClaim, 0), (whileHeld, await WordsLeftAsync(claim)));
        Assert.Contains(_retentionLog.Entries, entry =>
            entry.Message == "Claim evidence retention left 1 busy claimants for the next run");
    }

    [Fact]
    public async Task One_account_with_more_due_than_a_turn_holds_up_nobody()
    {
        // Security review ST-116 S-5: the claims of one account, all due longer than anyone else's.
        var hoarder = Guid.CreateVersion7();
        var claims = new List<Guid>();
        for (var number = 0; number < 3; number++)
            claims.Add(await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(400 - number), hoarder));
        claims.Add(await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(366))); // someone else's

        await RunAsync(RetentionJob(isOneRound: true, rowsPerTurn: 1), new { });
        var afterOneRound = await WordsLeftAsync(claims);
        await RunAsync(RetentionJob(isOneRound: false, rowsPerTurn: 1), new { });

        // One round, as no other starts once the run's time is up (C-6): a turn each, the hoarder's oldest first.
        Assert.Equal([0, WordsOfAClaim, WordsOfAClaim, 0], afterOneRound);
        Assert.Equal([0, 0, 0, 0], await WordsLeftAsync(claims));
    }

    [Fact]
    public async Task A_note_the_database_refuses_to_blank_stops_its_own_claimants_turn_only()
    {
        // Architect review of ST-116: the run is one transaction, so one such note would undo every day's deletions.
        var refused = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(400)); // the longest due: goes first
        await ExecuteAsync("""
            INSERT INTO provider.claim_responses (id, claim_id, responder_user_id, note)
            SELECT gen_random_uuid(), id, claimant_user_id, 'Written after the claim closed'
            FROM provider.claims WHERE id = @id
            """, refused);
        var another = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(366));

        await RunRetentionAsync();

        Assert.Equal((WordsOfAClaim + 1, 0), (await WordsLeftAsync(refused), await WordsLeftAsync(another)));
        Assert.Empty(await AuditAboutAsync(refused)); // nothing says that they are gone
        Assert.Single(_retentionLog.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task Any_other_database_error_fails_the_run()
    {
        var claim = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(366));
        var job = new ClaimEvidenceRetentionJob(new OutboxWriter(new UuidV7Generator()), new ClaimReviewOptions(),
            new FullAudit(), _retentionLog.For<ClaimEvidenceRetentionJob>());

        var error = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(job, new { }));

        Assert.Equal(PostgresErrorCodes.DiskFull, error.SqlState);
        Assert.Equal(WordsOfAClaim, await WordsLeftAsync(claim));
    }

    /// <summary>An audit log whose disk is full.</summary>
    private sealed class FullAudit : IAuditLog
    {
        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry,
            CancellationToken ct) =>
            throw new PostgresException("No space left on device", "ERROR", "ERROR", PostgresErrorCodes.DiskFull);
    }

    [Fact]
    public async Task With_one_claimant_a_round_the_longest_due_goes_first()
    {
        var younger = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(366));
        var older = await SeedClosedClaimAsync("WITHDRAWN", TimeSpan.FromDays(400));

        await RunAsync(RetentionJob(isOneRound: true, claimantsPerRound: 1), new { });

        Assert.Equal((0, WordsOfAClaim), (await WordsLeftAsync(older), await WordsLeftAsync(younger)));
    }

    [Theory]
    [InlineData("provider.claim_responses", "claim_id = @id")]
    [InlineData("provider.verification_case_notes",
        "case_id = (SELECT id FROM provider.verification_cases WHERE claim_id = @id)")]
    public async Task An_append_only_note_goes_only_when_it_is_old_and_its_claims_words_went(string table,
        string ofClaim)
    {
        // Security review ST-116 S-3: the app's own credential can set words_deleted_at, but can't make a note older.
        var lawful = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(400));
        await ExecuteAsync("UPDATE provider.claims SET words_deleted_at = now() WHERE id = @id", lawful);
        var unmarked = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(400));
        var young = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(358)); // its notes are a day older
        await ExecuteAsync("UPDATE provider.claims SET words_deleted_at = now() WHERE id = @id", young);
        var reopened = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(400));
        await ExecuteAsync("UPDATE provider.claims SET status = 'APPEALED', words_deleted_at = now() WHERE id = @id",
            reopened);
        var closedAgain = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(400));
        await ExecuteAsync("UPDATE provider.claims SET words_deleted_at = now() - interval '401 days' WHERE id = @id",
            closedAgain);

        foreach (var claim in new[] { unmarked, young, reopened, closedAgain })
            await RefusedAsync($"UPDATE {table} SET note = NULL WHERE {ofClaim}", claim);
        await RefusedAsync($"UPDATE {table} SET note = 'Something else' WHERE {ofClaim}", lawful);
        await RefusedAsync($"UPDATE {table} SET note = NULL, created_at = now() WHERE {ofClaim}", lawful);
        await RefusedAsync($"DELETE FROM {table} WHERE {ofClaim}", lawful);
        await RefusedAsync($"TRUNCATE {table}", lawful);
        await ExecuteAsync($"UPDATE {table} SET note = NULL WHERE {ofClaim}", lawful);
        await RefusedAsync($"UPDATE {table} SET note = NULL WHERE {ofClaim}", lawful); // gone once is gone
    }

    [Fact]
    public async Task The_words_gauge_tells_how_long_the_oldest_due_words_have_waited()
    {
        var none = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestDueWordsSeconds];
        await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(368)); // due 3 days ago
        await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(400)); // not due for years

        var waited = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestDueWordsSeconds];
        await RunRetentionAsync();

        Assert.Equal(0, none);
        Assert.InRange(waited, TimeSpan.FromDays(3).TotalSeconds - 60, TimeSpan.FromDays(3).TotalSeconds + 60);
        Assert.Equal(0, (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestDueWordsSeconds]);
    }

    [Fact]
    public async Task Staff_read_a_case_whose_words_are_deleted_and_see_since_when()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var staff = await steps.StaffAsync();
        await steps.AddResponseAndAppealAsync(claim);
        await ExecuteAsync("""
            UPDATE provider.claims SET status = 'REJECTED', note = 'Ours', decision_note = 'No' WHERE id = @id;
            INSERT INTO provider.verification_case_notes (id, case_id, author_user_id, note)
            SELECT gen_random_uuid(), id, gen_random_uuid(), 'Seen before' FROM provider.verification_cases
            WHERE claim_id = @id;
            """, claim.ClaimId);
        var before = await steps.JsonAsync(staff.Token, steps.CasePath(claim));
        await AgeAsync(claim.ClaimId, TimeSpan.FromDays(366));
        await RunRetentionAsync();

        var after = await steps.JsonAsync(staff.Token, steps.CasePath(claim));

        Assert.Equal(["Ours", "No", "Here is the licence you asked for.",
            "The shop has been ours since 2015, see the licence.", "Seen before"], WordsIn(before));
        Assert.Equal([null, null, null, null, null], WordsIn(after));
        Assert.Null(before.GetProperty("claim").GetProperty("wordsDeletedAt").GetString());
        Assert.NotNull(after.GetProperty("claim").GetProperty("wordsDeletedAt").GetString());
    }
}
