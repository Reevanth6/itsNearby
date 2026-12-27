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
/// ST-116: the claims with words that <c>ClaimRetentionTests.Words.cs</c> starts from, how it makes them older, and how
/// it looks for what is left of them.
/// </summary>
public sealed partial class ClaimRetentionTests
{
    /// <summary>The claim's note and message, then the case's reply, appeal and staff note, as API-90.2 gives
    /// them.</summary>
    private static List<string?> WordsIn(JsonElement read)
    {
        var (claim, history) = (read.GetProperty("claim"), read.GetProperty("history"));
        return
        [
            claim.GetProperty("note").GetString(), claim.GetProperty("decisionNote").GetString(),
            history.GetProperty("responses")[0].GetProperty("note").GetString(),
            history.GetProperty("appeals")[0].GetProperty("reason").GetString(),
            history.GetProperty("staffNotes")[0].GetProperty("note").GetString()
        ];
    }

    /// <summary>
    /// A claim sent in and closed some time ago, with every kind of words (<see cref="WordsOfAClaim"/>), its reply, its
    /// appeal and the staff's note written the day before it closed; no papers.
    /// </summary>
    private async Task<Guid> SeedClosedClaimAsync(string status, TimeSpan ago, Guid? claimant = null)
    {
        var claimId = Guid.CreateVersion7();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status, note,
              decision_note, decision_reason_code, submitted_at, created_at)
            VALUES (@claimId, @business::uuid, @claimant, 'RECLAIM_UNMANAGED', 'OWNER', @status, 'My shop', 'As agreed',
              'OTHER', now() - @ago - interval '2 days', now() - @ago - interval '3 days');
            UPDATE provider.claims SET closed_at = now() - @ago WHERE id = @claimId;
            INSERT INTO provider.verification_cases (id, claim_id, status, sla_due_at)
            VALUES (@caseId, @claimId, 'DECIDED', now() - @ago);
            INSERT INTO provider.verification_case_notes (id, case_id, author_user_id, note, created_at)
            VALUES (gen_random_uuid(), @caseId, gen_random_uuid(), 'Seen before', now() - @ago - interval '1 day');
            INSERT INTO provider.claim_responses (id, claim_id, responder_user_id, note, created_at)
            VALUES (gen_random_uuid(), @claimId, @claimant, 'Here it is', now() - @ago - interval '1 day');
            INSERT INTO provider.claim_appeals (id, claim_id, appellant_user_id, reason, status, decision_note,
              created_at)
            VALUES (gen_random_uuid(), @claimId, @claimant, 'It has been ours since 2015', 'DENIED', 'Nothing new',
              now() - @ago - interval '1 day');
            """, new
        {
            claimId, caseId = Guid.CreateVersion7(), business = ClosedBusiness, status, ago,
            claimant = claimant ?? Guid.CreateVersion7()
        });
        return claimId;
    }

    /// <summary>A claim taken through every step that has words, each with the marker in it, and turned down for
    /// good.</summary>
    private async Task<Guid> ClaimWithWordsEverywhereAsync(ProviderApiTestHost host, string marker)
    {
        var steps = new VerificationSteps(host, database);
        var claimant = await host.SignInAsync();
        var draft = await host.CreateDraftAsync(claimant, "Closed Plumbing");
        var created = await host.PostAsync("/v1/provider/claims", claimant,
            new { businessId = draft, relationship = "OWNER", note = $"My shop {marker}" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetString()!;
        await ReadyAndSubmitAsync(host, claimant, claimId);
        await ExecuteAsync("UPDATE provider.verification_cases SET queue = 'STANDARD' WHERE claim_id = @id",
            Guid.Parse(claimId));
        var claim = new SubmittedClaim(Guid.Parse(claimId), await ScalarAsync<Guid>(
            "SELECT id FROM provider.verification_cases WHERE claim_id = @id", Guid.Parse(claimId)),
            await ClaimantOfAsync(claimId), claimant, "", []);
        var moderator = await steps.StaffAsync();
        var (first, second) = (await steps.AdminAsync(), await steps.AdminAsync());

        await SucceedsAsync(steps.CaseActionAsync(moderator.Token, claim, "escalate",
            new { reasonCode = "SUSPECTED_FRAUD", note = $"Escalated {marker}" }));
        await SucceedsAsync(steps.CaseActionAsync(moderator.Token, claim, "link",
            new { businessId = ClosedBusiness, note = $"The same shop {marker}" }));
        await SucceedsAsync(steps.DecideAsync(first.Token, claim, new
        {
            decision = "REQUEST_INFO", reasonCode = "MORE_EVIDENCE_NEEDED", note = $"A clearer licence {marker}",
            internalNote = $"Ask again {marker}"
        }));
        await SucceedsAsync(host.PostAsync($"/v1/provider/claims/{claimId}/respond", claimant,
            new { note = $"Here it is {marker}" }));
        await SucceedsAsync(steps.DecideAsync(first.Token, claim, new
        {
            decision = "REJECT", reasonCode = "MISMATCH", note = $"The licence names another shop {marker}",
            internalNote = $"Seen before {marker}"
        }));
        await SucceedsAsync(host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant,
            new { reason = $"The shop has been ours since 2015 {marker}" }));
        await SucceedsAsync(steps.DecideAsync(second.Token, claim,
            new { decision = "DENY", reasonCode = "NO_NEW_EVIDENCE", note = $"Nothing new here {marker}" }));
        return claim.ClaimId;
    }

    private static async Task SucceedsAsync(Task<HttpResponseMessage> step)
    {
        var response = await step;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// A closed claim and all that hangs on it, this much older. The guards of the append-only tables are off for this
    /// one transaction (SET LOCAL).
    /// </summary>
    private async Task AgeAsync(Guid claimId, TimeSpan by)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("""
            SET LOCAL session_replication_role = replica;
            UPDATE provider.claims SET closed_at = closed_at - @by, created_at = created_at - @by WHERE id = @claimId;
            UPDATE provider.claim_responses SET created_at = created_at - @by WHERE claim_id = @claimId;
            UPDATE provider.verification_case_notes SET created_at = created_at - @by
            WHERE case_id = (SELECT id FROM provider.verification_cases WHERE claim_id = @claimId);
            """, new { claimId, by }, transaction);
        await transaction.CommitAsync();
    }

    /// <summary>How many of the claim's texts are still there, in every column that holds one.</summary>
    private Task<int> WordsLeftAsync(Guid claimId) => ScalarAsync<int>("""
        SELECT (SELECT num_nonnulls(note, decision_note) FROM provider.claims WHERE id = @id)
             + (SELECT count(note) FROM provider.claim_responses WHERE claim_id = @id)
             + (SELECT count(reason) + count(decision_note) FROM provider.claim_appeals WHERE claim_id = @id)
             + (SELECT count(staffs.note) FROM provider.verification_case_notes staffs
                JOIN provider.verification_cases review ON review.id = staffs.case_id WHERE review.claim_id = @id)
        """, claimId);

    private async Task<List<int>> WordsLeftAsync(IEnumerable<Guid> claimIds)
    {
        var left = new List<int>();
        foreach (var claimId in claimIds) left.Add(await WordsLeftAsync(claimId));
        return left;
    }

    /// <summary>Every table with a row that holds the text, as text or as the bytes of a <c>bytea</c>.</summary>
    private async Task<List<string>> TablesHoldingAsync(string text)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var tables = (await connection.QueryAsync<string>("""
            SELECT format('%I.%I', schema.nspname, tab.relname) FROM pg_class tab
            JOIN pg_namespace schema ON schema.oid = tab.relnamespace
            WHERE tab.relkind IN ('r', 'p') AND NOT tab.relispartition
              AND schema.nspname NOT IN ('pg_catalog', 'information_schema')
            ORDER BY 1
            """)).ToList();
        var holding = new List<string>();
        foreach (var table in tables)
            if (await connection.ExecuteScalarAsync<bool>($"""
                SELECT EXISTS (SELECT 1 FROM {table} held WHERE strpos(held::text, @text) > 0
                               OR strpos(held::text, encode(convert_to(@text, 'UTF8'), 'hex')) > 0)
                """, new { text }))
                holding.Add(table);
        return holding;
    }

    private async Task RefusedAsync(string sql, Guid id)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(sql, id));
        Assert.StartsWith("append-only table", refused.MessageText);
    }

    private async Task ExecuteAsync(string sql, Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, new { id });
    }

    private ClaimEvidenceRetentionJob RetentionJob(bool isOneRound, int claimantsPerRound = 100,
        int rowsPerTurn = 50) =>
        new(new OutboxWriter(new UuidV7Generator()), new ClaimReviewOptions(), TestAudit.Log,
            _retentionLog.For<ClaimEvidenceRetentionJob>())
        {
            LastRoundStartsWithin = isOneRound ? TimeSpan.Zero : RunLimit, ClaimantsPerRound = claimantsPerRound,
            RowsPerTurn = rowsPerTurn
        };
}
