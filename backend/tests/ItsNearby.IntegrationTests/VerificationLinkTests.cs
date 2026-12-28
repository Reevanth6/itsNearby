using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 AD-03: Link to existing listing (API-90.4b), DEC-045; design §27–§30; security
/// review S-11..S-14.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificationLinkTests(PostgresFixture database) : IAsyncLifetime
{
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
    public async Task A_link_moves_the_claim_to_the_listing_and_archives_the_draft()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedDraftClaimAsync();
        var draftId = await steps.ScalarAsync<Guid>("SELECT business_id FROM provider.claims WHERE id = @ClaimId",
            claim);
        await steps.ExecuteAsync("UPDATE provider.claim_evidence SET geotag_band = 'WITHIN_100_M' WHERE id = @id",
            new { id = claim.EvidenceIds[1] });
        var moderator = await steps.StaffAsync();
        var admin = await steps.AdminAsync();

        var before = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));
        var candidates = before.GetProperty("linkCandidates").EnumerateArray()
            .Select(candidate => candidate.GetProperty("businessId").GetString()).ToList();
        var response = await steps.CaseActionAsync(moderator.Token, claim, "link", LinkTo(ClosedBusiness));

        Assert.Contains(ClosedBusiness, candidates);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var linked = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal(ClosedBusiness, linked.GetProperty("business").GetProperty("id").GetString());
        Assert.Equal("RECLAIM_UNMANAGED", linked.GetProperty("claim").GetProperty("claimType").GetString());
        Assert.Equal("HIGH_RISK", linked.GetProperty("case").GetProperty("queue").GetString());
        Assert.Equal(0, linked.GetProperty("linkCandidates").GetArrayLength());
        Assert.Equal("ARCHIVED", await steps.ScalarAsync<string>(
            "SELECT publication_status FROM provider.businesses WHERE id = @draftId", new { draftId }));
        Assert.Equal("NOT_MEASURED", await steps.ScalarAsync<string>(
            "SELECT geotag_band FROM provider.claim_evidence WHERE id = @id", new { id = claim.EvidenceIds[1] }));
        Assert.Equal(1, await steps.ScalarAsync<int>("""
            SELECT count(*) FROM provider.claim_status_history
            WHERE claim_id = @ClaimId AND reason_code = 'LINKED_TO_EXISTING'
            """, claim));
        var (actor, diff) = await steps.AuditAsync("CLAIM_LINKED", claim.ClaimId);
        Assert.Equal(moderator.UserId, actor);
        Assert.Contains(draftId.ToString(), diff);
        await steps.AssertAuditNamesItsNoteAsync("CLAIM_LINKED", claim, "Same shop as the listed Closed Plumbing.");
        var payload = await steps.ScalarAsync<string>("""
            SELECT payload::text FROM platform.outbox_events WHERE type = 'ClaimLinked' AND payload->>'claimId' = @id
            """, new { id = claim.ClaimId.ToString() });
        Assert.Contains(ClosedBusiness, payload);
        Assert.DoesNotContain("Same shop", payload);
        var claimant = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claim.ClaimId}",
            claim.ClaimantToken);
        Assert.Contains("Closed Plumbing", await claimant.Content.ReadAsStringAsync());

        // S-11: whoever linked the claim doesn't decide it, even as an admin.
        var linkedByAdmin = await steps.SubmittedDraftClaimAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await steps.CaseActionAsync(admin.Token, linkedByAdmin, "link", LinkTo(ClosedBusiness))).StatusCode);
        var decidedByLinker = await steps.DecideAsync(admin.Token, linkedByAdmin, Approve);
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(decidedByLinker));
        // BUG-040: nor do they take it, and the case says so before they try.
        var taken = await host.PostAsync(VerificationSteps.AssignPath(linkedByAdmin.CaseId), admin.Token, new { });
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(taken));
        var read = await steps.JsonAsync(admin.Token, $"/v1/admin/verification/cases/{linkedByAdmin.CaseId}");
        Assert.Equal("LINKED", read.GetProperty("case").GetProperty("decisionBar").GetString());
    }

    [Fact]
    public async Task A_link_never_lowers_the_queue_and_joins_a_pending_claim_in_conflict()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();

        // A phone match makes the S-2 rule pass, so routing alone would say STANDARD; the case stays HIGH_RISK.
        var withPhone = await steps.SubmittedDraftClaimAsync();
        await steps.AddPhoneMatchAsync(withPhone.ClaimId);
        var kept = await steps.CaseActionAsync(moderator.Token, withPhone, "link", LinkTo(ClosedBusiness));
        Assert.Equal("HIGH_RISK", (await ProviderApiTestHost.JsonAsync(kept)).GetProperty("case")
            .GetProperty("queue").GetString());

        var rival = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var draft = await steps.SubmittedDraftClaimAsync();
        var grouped = await steps.CaseActionAsync(moderator.Token, draft, "link", LinkTo(ClosedBusiness));

        Assert.Equal(HttpStatusCode.OK, grouped.StatusCode);
        Assert.Equal("CONFLICT", (await ProviderApiTestHost.JsonAsync(grouped)).GetProperty("case")
            .GetProperty("queue").GetString());
        Assert.Equal(1, await steps.ScalarAsync<int>("""
            SELECT count(DISTINCT conflict_group_id) FROM provider.claims
            WHERE id IN (@first, @second) AND conflict_group_id IS NOT NULL
            """, new { first = rival.ClaimId, second = draft.ClaimId }));
        Assert.Equal("CONFLICT", await steps.ScalarAsync<string>(
            "SELECT queue FROM provider.verification_cases WHERE id = @CaseId", rival));
    }

    [Fact]
    public async Task A_linked_phone_otp_proves_the_draft_not_the_listing_so_the_case_goes_to_the_admins()
    {
        // S-2, S-12: a standard draft case whose phone OTP proved the draft's number goes to the admins once linked,
        // and its case view says no phone matches the listing.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();
        var standardDraft = await steps.SubmittedDraftClaimAsync();
        await steps.AddPhoneMatchAsync(standardDraft.ClaimId);
        await steps.ExecuteAsync("UPDATE provider.verification_cases SET queue = 'STANDARD' WHERE id = @CaseId",
            standardDraft);
        var standardLink = await steps.CaseActionAsync(moderator.Token, standardDraft, "link",
            LinkTo(ClosedBusiness));
        Assert.Equal(HttpStatusCode.OK, standardLink.StatusCode);
        var linked = await ProviderApiTestHost.JsonAsync(standardLink);
        Assert.Equal("HIGH_RISK", linked.GetProperty("case").GetProperty("queue").GetString());
        Assert.Contains("NO_PHONE_MATCH", linked.GetProperty("riskSignals").EnumerateArray()
            .Select(signal => signal.GetString()));
    }

    [Fact]
    public async Task A_link_to_a_listing_the_claimant_created_keeps_a_high_risk_case_and_routes_a_standard_one()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();
        var highRisk = await steps.SubmittedDraftClaimAsync();
        var standard = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("UPDATE provider.verification_cases SET queue = 'STANDARD' WHERE id = @CaseId",
            standard);

        // S-2 alone would route both STANDARD: the listing is the claimant's own creation.
        var ownListing = new { claimant = highRisk.ClaimantId, id = Guid.Parse(ClosedBusiness) };
        await steps.ExecuteAsync("UPDATE provider.businesses SET created_by = @claimant WHERE id = @id", ownListing);
        var kept = await steps.CaseActionAsync(moderator.Token, highRisk, "link", LinkTo(ClosedBusiness));
        await steps.ExecuteAsync("UPDATE provider.businesses SET created_by = @claimant WHERE id = @id",
            new { claimant = standard.ClaimantId, id = Guid.Parse(ClosedBusiness) });
        // The first claim is withdrawn, so the second link doesn't join it in conflict.
        await steps.ExecuteAsync("UPDATE provider.claims SET status = 'WITHDRAWN' WHERE id = @ClaimId", highRisk);
        var routed = await steps.CaseActionAsync(moderator.Token, standard, "link", LinkTo(ClosedBusiness));

        Assert.Equal("HIGH_RISK", (await ProviderApiTestHost.JsonAsync(kept)).GetProperty("case")
            .GetProperty("queue").GetString());
        Assert.Equal("STANDARD", (await ProviderApiTestHost.JsonAsync(routed)).GetProperty("case")
            .GetProperty("queue").GetString());
    }

    [Fact]
    public async Task A_link_is_refused_off_its_candidates_its_kind_of_case_or_to_a_listing_the_caller_is_part_of()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();
        var draft = await steps.SubmittedDraftClaimAsync();
        var existing = await steps.SubmittedClaimAsync(withPhoneMatch: true);

        var notCandidate = await steps.CaseActionAsync(moderator.Token, draft, "link", LinkTo(MainBusiness));
        var notDraft = await steps.CaseActionAsync(moderator.Token, existing, "link", LinkTo(ClosedBusiness));
        var noTarget = await steps.CaseActionAsync(moderator.Token, draft, "link",
            new { note = "A note long enough." });

        var roleHolder = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(roleHolder.UserId, Guid.Parse(ClosedBusiness));
        var partOfTarget = await steps.CaseActionAsync(roleHolder.Token, draft, "link", LinkTo(ClosedBusiness));

        var claimantHasOne = await steps.SubmittedDraftClaimAsync();
        var openClaim = await host.ClaimAsync(claimantHasOne.ClaimantToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        Assert.Equal(HttpStatusCode.Created, openClaim.StatusCode);
        var duplicateClaim = await steps.CaseActionAsync(moderator.Token, claimantHasOne, "link",
            LinkTo(ClosedBusiness));

        Assert.Equal("not_a_link_candidate", await AuthTestHost.ErrorCodeOf(notCandidate));
        Assert.Equal("case_not_linkable", await AuthTestHost.ErrorCodeOf(notDraft));
        Assert.Equal(HttpStatusCode.BadRequest, noTarget.StatusCode);
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(partOfTarget));
        Assert.Equal("link_target_not_claimable", await AuthTestHost.ErrorCodeOf(duplicateClaim));
        Assert.Equal("DRAFT", await steps.ScalarAsync<string>("""
            SELECT business.publication_status FROM provider.claims claim
            JOIN provider.businesses business ON business.id = claim.business_id WHERE claim.id = @ClaimId
            """, draft));
    }

    [Fact]
    public async Task A_link_to_a_verified_listing_asks_for_a_transfer_and_a_managed_one_becomes_a_claim_on_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();
        var draft = await steps.SubmittedDraftClaimAsync();
        var notOwnDraft = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("""
            UPDATE provider.businesses SET created_by = gen_random_uuid()
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId)
            """, notOwnDraft);
        await steps.ExecuteAsync("UPDATE provider.verification_cases SET status = 'ASSIGNED', assigned_to = @UserId "
            + "WHERE id = @CaseId", new { moderator.UserId, draft.CaseId });

        var assignedRead = await steps.JsonAsync(moderator.Token, steps.CasePath(draft));
        var notOwnRead = await steps.JsonAsync(moderator.Token, steps.CasePath(notOwnDraft));
        var notOwnLink = await steps.CaseActionAsync(moderator.Token, notOwnDraft, "link", LinkTo(ClosedBusiness));
        var noCreator = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("""
            UPDATE provider.businesses SET created_by = NULL
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId)
            """, noCreator);
        var noCreatorLink = await steps.CaseActionAsync(moderator.Token, noCreator, "link", LinkTo(ClosedBusiness));
        var published = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'PUBLISHED'
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId)
            """, published);
        var publishedLink = await steps.CaseActionAsync(moderator.Token, published, "link", LinkTo(ClosedBusiness));
        var inConflict = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("UPDATE provider.verification_cases SET queue = 'CONFLICT' WHERE id = @CaseId",
            inConflict);
        var conflictLink = await steps.CaseActionAsync(moderator.Token, inConflict, "link", LinkTo(ClosedBusiness));
        var conflictRead = await steps.JsonAsync(moderator.Token, steps.CasePath(inConflict));
        await steps.ExecuteAsync("UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id",
            new { id = Guid.Parse(ClosedBusiness) });
        var verified = await steps.CaseActionAsync(moderator.Token, draft, "link", LinkTo(ClosedBusiness));
        await steps.ExecuteAsync("""
            UPDATE provider.businesses SET verification_status = 'UNVERIFIED', management_status = 'MANAGED'
            WHERE id = @id
            """, new { id = Guid.Parse(ClosedBusiness) });
        var managed = await steps.CaseActionAsync(moderator.Token, draft, "link", LinkTo(ClosedBusiness));

        Assert.NotEqual(0, assignedRead.GetProperty("linkCandidates").GetArrayLength());
        Assert.Equal(0, notOwnRead.GetProperty("linkCandidates").GetArrayLength());
        Assert.Equal("case_not_linkable", await AuthTestHost.ErrorCodeOf(notOwnLink));
        Assert.Equal("case_not_linkable", await AuthTestHost.ErrorCodeOf(noCreatorLink));
        Assert.Equal("case_not_linkable", await AuthTestHost.ErrorCodeOf(publishedLink));
        Assert.Equal("case_not_linkable", await AuthTestHost.ErrorCodeOf(conflictLink));
        Assert.Equal(0, conflictRead.GetProperty("linkCandidates").GetArrayLength());
        Assert.Equal("ownership_transfer_required", await AuthTestHost.ErrorCodeOf(verified));
        Assert.Equal(HttpStatusCode.OK, managed.StatusCode);
        Assert.Equal("CLAIM_EXISTING", (await ProviderApiTestHost.JsonAsync(managed)).GetProperty("claim")
            .GetProperty("claimType").GetString());
    }
}
