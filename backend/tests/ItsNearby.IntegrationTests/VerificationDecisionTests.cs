using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 2: a staff decision on a claim or its appeal (API-90.4, SM-02, PROV-03, OPS-01; design §6; security
/// review S-2, S-4, S-5).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificationDecisionTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly object Approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };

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
    public async Task An_approval_verifies_the_business_and_announces_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();

        var response = await steps.DecideAsync(moderator.Token, claim, new
        {
            decision = "APPROVE",
            reasonCode = "PHONE_VERIFIED",
            note = "  ",
            internalNote = "Called the shop; owner confirmed.",
            evidenceDecisions = new[] { new { evidenceId = claim.EvidenceIds[0], status = "ACCEPTED" } }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var decided = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("DECIDED", decided.GetProperty("case").GetProperty("status").GetString());
        Assert.Equal("APPROVED", await steps.ClaimStatusAsync(claim.ClaimId));
        Assert.Equal("VERIFIED|MANAGED", await steps.ScalarAsync<string>(
            "SELECT verification_status || '|' || management_status FROM provider.businesses WHERE id = @id::uuid",
            new { id = ClosedBusiness }));
        Assert.Equal(2, await steps.ScalarAsync<int>(
            "SELECT count(*) FROM provider.business_status_history WHERE evidence_ref = @ClaimId", claim));
        Assert.Equal("ACCEPTED", await steps.ScalarAsync<string>(
            "SELECT status FROM provider.claim_evidence WHERE id = @id", new { id = claim.EvidenceIds[0] }));
        Assert.Equal(1, await steps.ScalarAsync<int>(
            "SELECT count(*) FROM provider.verification_case_notes WHERE case_id = @CaseId", claim));
        Assert.Equal(2, await steps.ScalarAsync<int>("""
            SELECT count(*) FROM platform.outbox_events
            WHERE type IN ('ProviderVerified', 'ClaimDecided') AND payload->>'claimId' = @id
            """, new { id = claim.ClaimId.ToString() }));
        var (actor, diff) = await steps.AuditAsync("CLAIM_DECIDED", claim.ClaimId);
        Assert.Equal(moderator.UserId, actor);
        Assert.Contains("\"to\": \"APPROVED\"", diff);
    }

    [Fact]
    public async Task The_claimant_reads_the_note_but_never_the_internal_one()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();

        var response = await steps.DecideAsync(moderator.Token, claim, new
        {
            decision = "REQUEST_INFO",
            reasonCode = "NAME_MISMATCH",
            note = "The licence names another shop.",
            internalNote = "Looks like the neighbour's licence."
        });
        var read = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claim.ClaimId}", claim.ClaimantToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await read.Content.ReadAsStringAsync();
        Assert.Contains("\"infoRequested\":\"The licence names another shop.\"", body);
        Assert.DoesNotContain("neighbour", body);
        Assert.Equal("UNVERIFIED", await steps.ScalarAsync<string>(
            "SELECT verification_status FROM provider.businesses WHERE id = @id::uuid", new { id = ClosedBusiness }));
    }

    [Fact]
    public async Task A_request_for_information_waits_on_the_claimant_and_needs_a_note()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();

        var withoutNote = await steps.DecideAsync(moderator.Token, claim,
            new { decision = "REQUEST_INFO", reasonCode = "UNREADABLE_DOCUMENT" });
        var asked = await steps.DecideAsync(moderator.Token, claim, new
        {
            decision = "REQUEST_INFO",
            reasonCode = "UNREADABLE_DOCUMENT",
            note = "Please upload a sharper scan."
        });

        Assert.Equal(HttpStatusCode.BadRequest, withoutNote.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        Assert.Equal("WAITING_ON_CLAIMANT",
            (await ProviderApiTestHost.JsonAsync(asked)).GetProperty("case").GetProperty("status").GetString());
        Assert.Equal("INFO_REQUESTED", await steps.ClaimStatusAsync(claim.ClaimId));
    }

    [Theory]
    [InlineData("{\"decision\":\"MAYBE\",\"reasonCode\":\"X\"}")]
    [InlineData("{\"reasonCode\":\"PHONE_VERIFIED\"}")]
    [InlineData("{\"decision\":\"APPROVE\"}")]
    [InlineData("{\"decision\":\"APPROVE\",\"reasonCode\":\"MISMATCH\"}")]
    [InlineData("{\"decision\":\"APPROVE\",\"reasonCode\":\"PHONE_VERIFIED\",\"note\":\"LONG\"}")]
    [InlineData("{\"decision\":\"APPROVE\",\"reasonCode\":\"PHONE_VERIFIED\",\"internalNote\":\"LONG\"}")]
    [InlineData("{\"decision\":\"APPROVE\",\"reasonCode\":\"PHONE_VERIFIED\",\"evidenceDecisions\":" +
                "[{\"evidenceId\":\"0194c040-0000-7000-8000-000000000001\",\"status\":\"MAYBE\"}]}")]
    public async Task A_malformed_decision_is_refused(string json)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        var body = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
            json.Replace("\"LONG\"", $"\"{new string('x', 2001)}\""));

        var response = await steps.DecideAsync(moderator.Token, claim, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SUBMITTED", await steps.ClaimStatusAsync(claim.ClaimId));
    }

    [Fact]
    public async Task Evidence_of_another_claim_is_refused_and_nothing_changes()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();

        var response = await steps.DecideAsync(moderator.Token, claim, new
        {
            decision = "APPROVE",
            reasonCode = "PHONE_VERIFIED",
            evidenceDecisions = new[] { new { evidenceId = Guid.CreateVersion7(), status = "ACCEPTED" } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("SUBMITTED", await steps.ClaimStatusAsync(claim.ClaimId));
    }

    [Fact]
    public async Task A_decision_names_the_version_it_read()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();

        var stale = await steps.DecideAsync(moderator.Token, claim, Approve, version: 1);
        var missing = await host.SendAsync(HttpMethod.Post, VerificationSteps.DecisionPath(claim.CaseId),
            moderator.Token, Approve, new Dictionary<string, string> { ["Idempotency-Key"] = "k-" + Guid.NewGuid() });
        var unknown = await steps.DecideAsync(moderator.Token, claim with { CaseId = Guid.CreateVersion7() },
            Approve, version: 1);

        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task No_one_decides_a_case_they_are_part_of_or_another_has()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(asStaff: true, withPhoneMatch: true);
        var claimant = new StaffMember(claim.ClaimantToken, claim.ClaimantId, claim.ClaimantPhone);
        var owner = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(owner.UserId, Guid.Parse(ClosedBusiness));
        var holder = await steps.StaffAsync();
        var other = await steps.StaffAsync();
        var assigned = await host.PostAsync(VerificationSteps.AssignPath(claim.CaseId), holder.Token,
            new { assigneeId = holder.UserId });

        var asClaimant = await steps.DecideAsync(claimant.Token, claim, Approve);
        var asOwner = await steps.DecideAsync(owner.Token, claim, Approve);
        var asOther = await steps.DecideAsync(other.Token, claim, Approve);

        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asClaimant.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asOwner.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, asOther.StatusCode);
        Assert.Equal("IN_REVIEW", await steps.ClaimStatusAsync(claim.ClaimId));
    }

    [Fact]
    public async Task A_high_risk_case_waits_for_an_admin()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var admin = await steps.AdminAsync();

        var asModerator = await steps.DecideAsync(moderator.Token, claim, Approve);
        var asAdmin = await steps.DecideAsync(admin.Token, claim, Approve);

        Assert.Equal("HIGH_RISK", await steps.ScalarAsync<string>(
            "SELECT queue FROM provider.verification_cases WHERE id = @CaseId", claim));
        Assert.Equal(HttpStatusCode.Forbidden, asModerator.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);
    }

    [Fact]
    public async Task Approving_one_claim_of_a_conflict_rejects_the_others()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var winner = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var loser = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var admin = await steps.AdminAsync();

        var response = await steps.DecideAsync(admin.Token, winner, Approve);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("REJECTED", await steps.ClaimStatusAsync(loser.ClaimId));
        Assert.Equal("CONFLICT_RESOLVED|CLOSED", await steps.ScalarAsync<string>("""
            SELECT claim.decision_reason_code || '|' || review.status
            FROM provider.claims claim JOIN provider.verification_cases review ON review.claim_id = claim.id
            WHERE claim.id = @ClaimId
            """, loser));
        Assert.Equal(1, await steps.AuditCountAsync("CLAIM_DECIDED", loser.ClaimId));
    }

    [Fact]
    public async Task A_rival_under_appeal_has_its_appeal_closed_when_another_claim_is_approved()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var winner = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var rival = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var admin = await steps.AdminAsync();
        await steps.DecideAsync(admin.Token, rival,
            new { decision = "REJECT", reasonCode = "MISMATCH", note = "The licence names another shop." });
        var appealed = await host.PostAsync($"/v1/provider/claims/{rival.ClaimId}/appeals", rival.ClaimantToken,
            new { reason = "The shop has been ours since 2015, see the licence." });

        var approved = await steps.DecideAsync(admin.Token, winner, Approve);

        Assert.Equal(HttpStatusCode.Created, appealed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal("REJECTED", await steps.ClaimStatusAsync(rival.ClaimId));
        Assert.Equal("DENIED", await steps.ScalarAsync<string>(
            "SELECT status FROM provider.claim_appeals WHERE claim_id = @ClaimId", rival));
    }

    [Fact]
    public async Task An_appeal_is_decided_by_another_admin()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.AdminAsync();
        var second = await steps.AdminAsync();
        var rejected = await steps.DecideAsync(first.Token, claim,
            new { decision = "REJECT", reasonCode = "MISMATCH", note = "The licence names another shop." });
        var rejectedRead = await (await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claim.ClaimId}",
            claim.ClaimantToken)).Content.ReadAsStringAsync();
        var appealed = await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/appeals", claim.ClaimantToken,
            new { reason = "The shop has been ours since 2015, see the licence." });

        var wrongDecision = await steps.DecideAsync(second.Token, claim, Approve);
        var sameReviewer = await steps.DecideAsync(first.Token, claim,
            new { decision = "DENY", reasonCode = "DECISION_CONFIRMED", note = "The licence is still not theirs." });
        var upheld = await steps.DecideAsync(second.Token, claim,
            new { decision = "UPHOLD", reasonCode = "NEW_EVIDENCE", note = "The new licence settles it." });

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.Created, appealed.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongDecision.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, sameReviewer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, upheld.StatusCode);
        Assert.Contains("\"decisionNote\":\"The licence names another shop.\"", rejectedRead);
        Assert.Equal("IN_REVIEW", await steps.ClaimStatusAsync(claim.ClaimId));
        Assert.Equal("UPHELD", await steps.ScalarAsync<string>(
            "SELECT status FROM provider.claim_appeals WHERE claim_id = @ClaimId", claim));
        Assert.Equal(1, await steps.AuditCountAsync("CLAIM_APPEAL_DECIDED", claim.ClaimId));
    }

    [Fact]
    public async Task A_denied_appeal_is_final()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.AdminAsync();
        var second = await steps.AdminAsync();
        await steps.DecideAsync(first.Token, claim,
            new { decision = "REJECT", reasonCode = "MISMATCH", note = "The licence names another shop." });
        await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/appeals", claim.ClaimantToken,
            new { reason = "The shop has been ours since 2015, see the licence." });
        // The test clock stands still, and the appeal's time is the database's: the denial comes after it, as live.
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(1));

        var denied = await steps.DecideAsync(second.Token, claim,
            new { decision = "DENY", reasonCode = "NO_NEW_EVIDENCE", note = "Nothing new was sent with the appeal." });
        var again = await steps.DecideAsync(second.Token, claim, Approve);
        // BUG-019 (PROV-03.2, once per rejection): the denial sets decided_at again, and the claim must not read as
        // a fresh rejection to appeal.
        var read = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/claims/{claim.ClaimId}", claim.ClaimantToken));
        var secondAppeal = await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/appeals", claim.ClaimantToken,
            new { reason = "The shop has been ours since 2015, see the licence again." });

        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        Assert.False(read.GetProperty("appealable").GetBoolean());
        Assert.Equal("appeal_not_allowed", await AuthTestHost.ErrorCodeOf(secondAppeal));
        Assert.Equal("REJECTED", await steps.ClaimStatusAsync(claim.ClaimId));
        Assert.Equal("DENIED", await steps.ScalarAsync<string>(
            "SELECT status FROM provider.claim_appeals WHERE claim_id = @ClaimId", claim));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
    }

    [Fact]
    public async Task Two_decisions_at_once_leave_one_winner()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.StaffAsync();
        var second = await steps.StaffAsync();
        var version = await steps.ClaimVersionAsync(claim.ClaimId);

        var responses = await Task.WhenAll(
            steps.DecideAsync(first.Token, claim, Approve, version),
            steps.DecideAsync(second.Token, claim, Approve, version));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, await steps.AuditCountAsync("CLAIM_DECIDED", claim.ClaimId));
    }
}
