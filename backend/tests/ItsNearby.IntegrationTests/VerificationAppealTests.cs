using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 2 follow-up: appeals around an approval (PROV-03.2, EVT-07, D038; design §18). Split from
/// <see cref="VerificationDecisionTests"/> by responsibility.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificationAppealTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Reason = "The shop has been ours since 2015, see the licence.";

    private static readonly object Approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };
    private static readonly object Reject =
        new { decision = "REJECT", reasonCode = "MISMATCH", note = "The licence names another shop." };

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
    public async Task An_upheld_appeal_tells_the_claimant()
    {
        // EVT-07: every decision is announced; an upheld appeal sends the claim back IN_REVIEW.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.AdminAsync();
        var second = await steps.AdminAsync();
        await steps.DecideAsync(first.Token, claim, Reject);
        await AppealAsync(host, claim);

        var upheld = await steps.DecideAsync(second.Token, claim,
            new { decision = "UPHOLD", reasonCode = "NEW_EVIDENCE", note = "The new licence settles it." });

        Assert.Equal(HttpStatusCode.OK, upheld.StatusCode);
        Assert.Equal("NEW_EVIDENCE", await steps.ScalarAsync<string>("""
            SELECT payload->>'reasonCode' FROM platform.outbox_events
            WHERE type = 'ClaimDecided' AND payload->>'claimId' = @id AND payload->>'status' = 'IN_REVIEW'
            """, new { id = claim.ClaimId.ToString() }));
    }

    [Fact]
    public async Task No_claim_is_appealed_once_another_has_verified_the_business()
    {
        // D038: after another claim wins, taking the business over is a transfer, for an earlier rejection and for
        // the CONFLICT_RESOLVED one alike; the claim read says so before the claimant tries.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var winner = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var rejectedEarlier = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var outvoted = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var admin = await steps.AdminAsync();
        await steps.DecideAsync(admin.Token, rejectedEarlier, Reject);
        Assert.Equal(HttpStatusCode.OK, (await steps.DecideAsync(admin.Token, winner, Approve)).StatusCode);

        var read = await steps.JsonAsync(rejectedEarlier.ClaimantToken,
            $"/v1/provider/claims/{rejectedEarlier.ClaimId}");
        var earlierAppeal = await AppealAsync(host, rejectedEarlier);
        var outvotedAppeal = await AppealAsync(host, outvoted);

        Assert.False(read.GetProperty("appealable").GetBoolean());
        Assert.Equal("appeal_not_allowed", await AuthTestHost.ErrorCodeOf(earlierAppeal));
        Assert.Equal("appeal_not_allowed", await AuthTestHost.ErrorCodeOf(outvotedAppeal));
        Assert.Equal("REJECTED", await steps.ClaimStatusAsync(rejectedEarlier.ClaimId));
    }

    [Fact]
    public async Task An_appeal_that_raced_an_approval_cannot_be_approved()
    {
        // The appeal reads the business without its lock, so it can land just after a rival's approval; the
        // decision, which holds the business, refuses then (D038).
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.AdminAsync();
        var second = await steps.AdminAsync();
        await steps.DecideAsync(first.Token, claim, Reject);
        Assert.Equal(HttpStatusCode.Created, (await AppealAsync(host, claim)).StatusCode);
        await steps.ExecuteAsync(
            "UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id::uuid",
            new { id = ClosedBusiness });
        await steps.DecideAsync(second.Token, claim,
            new { decision = "UPHOLD", reasonCode = "NEW_EVIDENCE", note = "The new licence settles it." });

        var third = await steps.AdminAsync();
        await steps.GrantBusinessRoleAsync(third.UserId, Guid.Parse(ClosedBusiness));

        var byPartOfCase = await steps.DecideAsync(third.Token, claim, Approve);
        var byFirstReviewer = await steps.DecideAsync(first.Token, claim, Approve);
        var approved = await steps.DecideAsync(second.Token, claim, Approve);

        // Who may decide is checked first: the role holder and the rejection's reviewer (SameReviewer) hear why.
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byPartOfCase));
        Assert.Equal(HttpStatusCode.Forbidden, byFirstReviewer.StatusCode);
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byFirstReviewer));
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Equal("ownership_transfer_required", await AuthTestHost.ErrorCodeOf(approved));
        Assert.Equal("IN_REVIEW", await steps.ClaimStatusAsync(claim.ClaimId));
        Assert.Equal(0, await steps.ScalarAsync<int>(
            "SELECT count(*) FROM platform.outbox_events WHERE type = 'ProviderVerified' AND payload->>'claimId' = @id",
            new { id = claim.ClaimId.ToString() }));
    }

    [Fact]
    public async Task Who_refused_a_claim_cannot_take_its_appeal_and_is_told_so_before()
    {
        // BUG-040 (J10, OPS-01.4): the decision was refused, but the case could be taken and its form filled in.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.AdminAsync();
        var second = await steps.AdminAsync();
        await steps.DecideAsync(first.Token, claim, Reject);
        Assert.Equal(HttpStatusCode.Created, (await AppealAsync(host, claim)).StatusCode);
        var path = VerificationSteps.AssignPath(claim.CaseId);

        var taken = await host.PostAsync(path, first.Token, new { });
        var given = await host.PostAsync(path, second.Token, new { assigneeId = first.UserId });
        var toFirst = await DecisionBarAsync(steps, first, claim);
        var toSecond = await DecisionBarAsync(steps, second, claim);
        var handedOn = await host.PostAsync(path, first.Token, new { assigneeId = second.UserId });

        foreach (var refused in new[] { taken, given })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(refused));
        }
        Assert.Equal("DECIDED_BEFORE", toFirst);
        Assert.Null(toSecond);
        Assert.Equal(HttpStatusCode.OK, handedOn.StatusCode);
    }

    private static async Task<string?> DecisionBarAsync(VerificationSteps steps, StaffMember staff,
        SubmittedClaim claim) =>
        (await steps.JsonAsync(staff.Token, $"/v1/admin/verification/cases/{claim.CaseId}"))
            .GetProperty("case").GetProperty("decisionBar").GetString();

    private static Task<HttpResponseMessage> AppealAsync(ProviderApiTestHost host, SubmittedClaim claim) =>
        host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/appeals", claim.ClaimantToken, new { reason = Reason });
}
