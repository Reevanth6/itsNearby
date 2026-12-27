using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 AD-03: Escalate (API-90.4a) and Link to existing listing (API-90.4b), DEC-045; design §27–§30; security
/// review S-11..S-14.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificationCaseActionTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly object Escalation =
        new { reasonCode = "SUSPECTED_FRAUD", note = "The GST name differs from the shop board." };

    private static readonly object Approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };

    private static object LinkTo(string businessId) =>
        new { businessId, note = "Same shop as the listed Closed Plumbing." };

    public async Task InitializeAsync()
    {
        await WriteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    public async Task DisposeAsync()
    {
        await DeleteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    [Fact]
    public async Task An_escalation_hands_a_standard_case_to_the_admins_and_tells_the_claimant_nothing()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        var outboxBefore = await OutboxCountAsync(steps, claim);

        var response = await steps.CaseActionAsync(moderator.Token, claim, "escalate", Escalation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var info = (await ProviderApiTestHost.JsonAsync(response)).GetProperty("case");
        Assert.Equal("HIGH_RISK", info.GetProperty("queue").GetString());
        Assert.Equal("OPEN", info.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, info.GetProperty("assignee").ValueKind);
        Assert.Equal("SUSPECTED_FRAUD", info.GetProperty("escalation").GetProperty("reasonCode").GetString());
        var read = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));
        Assert.Contains("GST name differs", read.GetProperty("history").GetProperty("staffNotes")[0]
            .GetProperty("note").GetString());
        var (actor, diff) = await steps.AuditAsync("CASE_ESCALATED", claim.ClaimId);
        Assert.Equal(moderator.UserId, actor);
        Assert.Contains("HIGH_RISK", diff);
        await steps.AssertAuditNamesItsNoteAsync("CASE_ESCALATED", claim, "The GST name differs from the shop board.");
        Assert.Equal(outboxBefore, await OutboxCountAsync(steps, claim));

        // A moderator no longer decides it, and the claimant's read shows neither the queue nor the note (S-5).
        var decided = await steps.DecideAsync(moderator.Token, claim, Approve);
        Assert.Equal(HttpStatusCode.Forbidden, decided.StatusCode);
        var claimant = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claim.ClaimId}",
            claim.ClaimantToken);
        var body = await claimant.Content.ReadAsStringAsync();
        Assert.DoesNotContain("HIGH_RISK", body);
        Assert.DoesNotContain("GST name differs", body);
    }

    [Fact]
    public async Task An_escalation_is_refused_unless_it_is_well_formed_open_standard_and_the_callers()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        // One claim on Closed Plumbing (more would form a conflict); the others are on the claimants' own drafts.
        var standard = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var highRisk = await steps.SubmittedDraftClaimAsync();
        var ownClaim = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("""
            UPDATE provider.verification_cases SET queue = 'STANDARD' WHERE id = @CaseId;
            INSERT INTO identity.role_assignments (id, user_id, role)
            VALUES (gen_random_uuid(), @ClaimantId, 'MODERATOR');
            """, ownClaim);
        await StaffFactorSteps.VerifiedAsync(database.DataSource, ownClaim.ClaimantId, host.Auth.Clock.UtcNow);
        var moderator = await steps.StaffAsync();
        var colleague = await steps.StaffAsync();

        var badReason = await steps.CaseActionAsync(moderator.Token, standard, "escalate",
            new { reasonCode = "BORED", note = "A note long enough." });
        var shortNote = await steps.CaseActionAsync(moderator.Token, standard, "escalate",
            new { reasonCode = "OTHER", note = "short" });
        var notStandard = await steps.CaseActionAsync(moderator.Token, highRisk, "escalate", Escalation);
        var stale = await steps.CaseActionAsync(moderator.Token, standard, "escalate", Escalation, version: 99);
        var own = await steps.CaseActionAsync(ownClaim.ClaimantToken, ownClaim, "escalate", Escalation);
        await steps.ExecuteAsync("UPDATE provider.verification_cases SET assigned_to = @UserId WHERE id = @caseId",
            new { colleague.UserId, caseId = standard.CaseId });
        var heldByColleague = await steps.CaseActionAsync(moderator.Token, standard, "escalate", Escalation);

        Assert.Equal(HttpStatusCode.BadRequest, badReason.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, shortNote.StatusCode);
        Assert.Equal("case_not_escalatable", await AuthTestHost.ErrorCodeOf(notStandard));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(own));
        Assert.Equal("case_assigned_to_other", await AuthTestHost.ErrorCodeOf(heldByColleague));
        Assert.Equal("STANDARD", await steps.ScalarAsync<string>(
            "SELECT queue FROM provider.verification_cases WHERE id = @CaseId", standard));
    }

    [Fact]
    public async Task An_unknown_badly_formed_or_closed_case_action_is_refused()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();
        var standard = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var unknown = standard with { CaseId = Guid.NewGuid() };
        var draft = await steps.SubmittedDraftClaimAsync();

        var noReason = await steps.CaseActionAsync(moderator.Token, standard, "escalate",
            new { note = "Long enough." });
        var noNote = await steps.CaseActionAsync(moderator.Token, standard, "escalate", new { reasonCode = "OTHER" });
        var longNote = await steps.CaseActionAsync(moderator.Token, standard, "escalate",
            new { reasonCode = "OTHER", note = new string('x', 5000) });
        var escalateUnknown = await steps.CaseActionAsync(moderator.Token, unknown, "escalate", Escalation);
        var linkUnknown = await steps.CaseActionAsync(moderator.Token, unknown, "link", LinkTo(ClosedBusiness));
        var staleLink = await steps.CaseActionAsync(moderator.Token, draft, "link", LinkTo(ClosedBusiness), 99);
        await steps.SetCaseStatusAsync(standard.CaseId, "DECIDED");
        await steps.SetCaseStatusAsync(draft.CaseId, "DECIDED");
        var escalateDecided = await steps.CaseActionAsync(moderator.Token, standard, "escalate", Escalation);
        var linkDecided = await steps.CaseActionAsync(moderator.Token, draft, "link", LinkTo(ClosedBusiness));
        var decidedRead = await steps.JsonAsync(moderator.Token, steps.CasePath(draft));

        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longNote.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, escalateUnknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, linkUnknown.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleLink.StatusCode);
        Assert.Equal("case_not_escalatable", await AuthTestHost.ErrorCodeOf(escalateDecided));
        Assert.Equal("case_not_linkable", await AuthTestHost.ErrorCodeOf(linkDecided));
        Assert.Equal(0, decidedRead.GetProperty("linkCandidates").GetArrayLength());
    }

    [Fact]
    public async Task An_escalation_and_a_decision_at_once_leave_one_outcome()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        var version = await steps.ClaimVersionAsync(claim.ClaimId);

        var outcomes = await Task.WhenAll(
            steps.CaseActionAsync(moderator.Token, claim, "escalate", Escalation, version),
            steps.DecideAsync(moderator.Token, claim, Approve, version));

        Assert.Single(outcomes, outcome => outcome.StatusCode == HttpStatusCode.OK);
        var queueAndClaim = await steps.ScalarAsync<string>("""
            SELECT review.queue || '|' || claim.status FROM provider.verification_cases review
            JOIN provider.claims claim ON claim.id = review.claim_id WHERE review.id = @CaseId
            """, claim);
        Assert.Contains(queueAndClaim, new[] { "HIGH_RISK|SUBMITTED", "STANDARD|APPROVED" });
    }

    [Fact]
    public async Task The_escalation_reasons_are_the_ones_the_database_accepts()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var definition = await connection.ExecuteScalarAsync<string>("""
            SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_vcase_escalation_reason'
            """);

        var accepted = System.Text.RegularExpressions.Regex.Matches(definition!, "'([A-Z_]+)'")
            .Select(match => match.Groups[1].Value).ToHashSet();
        Assert.Equal(ItsNearby.Modules.Provider.CaseActions.EscalationReasons.Order(), accepted.Order());
    }

    private static Task<int> OutboxCountAsync(VerificationSteps steps, SubmittedClaim claim) =>
        steps.ScalarAsync<int>("SELECT count(*) FROM platform.outbox_events WHERE payload->>'claimId' = @id",
            new { id = claim.ClaimId.ToString() });
}
