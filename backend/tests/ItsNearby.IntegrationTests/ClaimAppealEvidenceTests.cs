using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-093 (DEC-066, design Docs/design/ST-093-appeal-files.md §4): files added to a rejected claim while it can be
/// appealed, removed again until the appeal is sent, and sent with it; each round of files (a draft, a reply, an
/// appeal) holds up to 5 of its own (PROV-02.3). The rejection is a real moderator decision, so its history row is the
/// one the rules read.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimAppealEvidenceTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Reason = "The new licence shows my name; the old one was my father's.";

    private static readonly object Reject =
        new { decision = "REJECT", reasonCode = "MISMATCH", note = "The licence names another person." };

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
    public async Task Files_added_since_the_rejection_go_with_the_appeal_and_the_admin_sees_them()
    {
        await using var host = new ProviderApiTestHost(database);
        var (steps, claim) = await RejectedClaimAsync(host);
        var licence = await AttachAsync(host, claim, "TRADE_LICENSE");
        var bill = await AttachAsync(host, claim, "UTILITY_BILL");

        // Duplicates and the client's order don't matter (design §4.4, §4.7).
        var appeal = await AppealAsync(host, claim, [bill, licence, bill]);
        var later = await AttachRawAsync(host, claim, "UTILITY_BILL");
        var removal = await RemoveAsync(host, claim, bill);
        var reviewer = await steps.AdminAsync();
        var read = await steps.JsonAsync(reviewer.Token, steps.CasePath(claim));

        Assert.Equal(HttpStatusCode.Created, appeal.StatusCode);
        Assert.Equal(new[] { licence, bill }.Order(), await AppealFilesAsync(claim));
        var appeals = read.GetProperty("history").GetProperty("appeals").EnumerateArray().ToList();
        Assert.Equal(new[] { licence, bill }.Order(), Assert.Single(appeals).GetProperty("evidenceIds").EnumerateArray()
            .Select(id => Guid.Parse(id.GetString()!)));
        Assert.Equal(2, await AppealAuditFilesAsync(claim));
        // Once sent, the appeal is in review: no more files, no removal.
        Assert.Equal((HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity),
            (later.StatusCode, removal.StatusCode));
    }

    [Fact]
    public async Task An_appeal_holds_five_new_files_whatever_the_claim_already_has()
    {
        await using var host = new ProviderApiTestHost(database);
        var (_, claim) = await RejectedClaimAsync(host);
        var submitted = await EvidenceCountAsync(claim.ClaimId);

        for (var file = 0; file < 5; file++) await AttachAsync(host, claim, "UTILITY_BILL");
        var sixth = await AttachRawAsync(host, claim, "UTILITY_BILL");

        Assert.Equal(HttpStatusCode.Conflict, sixth.StatusCode);
        Assert.Equal(submitted + 5, await EvidenceCountAsync(claim.ClaimId));
    }

    [Fact]
    public async Task A_reply_holds_five_new_files_since_its_request()
    {
        // DEC-066 item 4: the whole-claim cap would refuse every file once the claim holds 5.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);
        await ClaimSteps.DecideAsync(database, claimId, "INFO_REQUESTED", "A clearer licence, please.");
        for (var file = 0; file < 3; file++) await AttachToAsync(host, claimant, claimId, HttpStatusCode.Created);
        await ClaimSteps.DecideAsync(database, claimId, "INFO_REQUESTED", "And the rent agreement, please.");
        Assert.Equal(5, await EvidenceCountAsync(Guid.Parse(claimId)));

        for (var file = 0; file < 5; file++) await AttachToAsync(host, claimant, claimId, HttpStatusCode.Created);
        await AttachToAsync(host, claimant, claimId, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_file_added_since_the_rejection_can_be_removed_until_the_appeal()
    {
        await using var host = new ProviderApiTestHost(database);
        var (_, claim) = await RejectedClaimAsync(host);
        var submitted = await EvidenceCountAsync(claim.ClaimId);
        var mistaken = await AttachAsync(host, claim, "UTILITY_BILL");

        var removed = await RemoveAsync(host, claim, mistaken);
        var original = await RemoveAsync(host, claim, claim.EvidenceIds[0]);
        var unknown = await RemoveAsync(host, claim, Guid.NewGuid());
        var stranger = await host.SendAsync(HttpMethod.Delete,
            $"/v1/provider/claims/{claim.ClaimId}/evidence/{mistaken}", await host.SignInAsync());

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, original.StatusCode); // from before the rejection
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (unknown.StatusCode, stranger.StatusCode));
        Assert.Equal(submitted, await EvidenceCountAsync(claim.ClaimId));
    }

    [Fact]
    public async Task A_rejection_past_its_window_takes_no_files()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, evidenceId) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);
        await ClaimSteps.DecideAsync(database, claimId, "REJECTED", "No.", decidedAgo: TimeSpan.FromDays(31));

        await AttachToAsync(host, claimant, claimId, HttpStatusCode.UnprocessableEntity);
        var removal = await host.SendAsync(HttpMethod.Delete,
            $"/v1/provider/claims/{claimId}/evidence/{evidenceId}", claimant);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, removal.StatusCode);
    }

    [Fact]
    public async Task No_files_after_a_denied_appeal_or_once_another_claim_won()
    {
        // Security ST-093 S-2: a denial resets the decision time, so only "the appeal was used" refuses (BUG-019);
        // a business verified by another claim makes a takeover a transfer (D038). Another claimant gets 404.
        await using var host = new ProviderApiTestHost(database);
        var (steps, denied) = await RejectedClaimAsync(host);
        Assert.Equal(HttpStatusCode.Created, (await AppealAsync(host, denied, [])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await steps.DecideAsync((await steps.AdminAsync()).Token, denied,
            new { decision = "DENY", reasonCode = "NO_NEW_EVIDENCE", note = "Nothing new." })).StatusCode);
        var afterDenial = await AttachRawAsync(host, denied, "UTILITY_BILL");
        var (_, outvoted) = await RejectedClaimAsync(host, steps);
        var stranger = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{outvoted.ClaimId}/evidence",
            await host.SignInAsync(), new
            {
                evidenceType = "UTILITY_BILL",
                mediaAssetId = await EvidenceFiles.UploadAsync(host, database, outvoted.ClaimantToken,
                    "application/pdf")
            });
        var winner = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        Assert.Equal(HttpStatusCode.OK, (await steps.DecideAsync((await steps.AdminAsync()).Token, winner,
            new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" })).StatusCode);
        var afterWin = await AttachRawAsync(host, outvoted, "UTILITY_BILL");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, afterDenial.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, afterWin.StatusCode);
    }

    [Fact]
    public async Task An_appeal_names_only_new_files_of_its_own_claim()
    {
        await using var host = new ProviderApiTestHost(database);
        var (steps, claim) = await RejectedClaimAsync(host);
        var (_, other) = await RejectedClaimAsync(host, steps);
        var othersFile = await AttachAsync(host, other, "UTILITY_BILL");
        var purged = await AttachAsync(host, claim, "UTILITY_BILL");
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE provider.claim_evidence SET purged_at = now() WHERE id = @purged",
                new { purged });

        var oldFile = await AppealAsync(host, claim, [claim.EvidenceIds[0]]);
        var foreign = await AppealAsync(host, claim, [othersFile]);
        var unknown = await AppealAsync(host, claim, [Guid.NewGuid()]);
        var purgedFile = await AppealAsync(host, claim, [purged]);
        var tooMany = await AppealAsync(host, claim, Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList());
        var none = await AppealAsync(host, claim, []);

        // One answer for a foreign file and an unknown one: nothing says another claimant's file exists.
        Assert.All([oldFile, foreign, unknown, purgedFile, tooMany],
            refused => Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode));
        Assert.Equal(await BodyOf(foreign), await BodyOf(unknown));
        Assert.Contains("at most 5", await BodyOf(tooMany)); // refused for its size, before any lookup
        Assert.Equal(HttpStatusCode.Created, none.StatusCode); // DEC-066 item 3: files are optional
        Assert.Empty(await AppealFilesAsync(claim));
    }

    private async Task<(VerificationSteps Steps, SubmittedClaim Claim)> RejectedClaimAsync(ProviderApiTestHost host,
        VerificationSteps? shared = null)
    {
        var steps = shared ?? new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        Assert.Equal(HttpStatusCode.OK,
            (await steps.DecideAsync((await steps.AdminAsync()).Token, claim, Reject)).StatusCode);
        return (steps, claim);
    }

    private async Task<Guid> AttachAsync(ProviderApiTestHost host, SubmittedClaim claim, string evidenceType)
    {
        var response = await AttachRawAsync(host, claim, evidenceType);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return Guid.Parse((await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!);
    }

    private async Task<HttpResponseMessage> AttachRawAsync(ProviderApiTestHost host, SubmittedClaim claim,
        string evidenceType)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claim.ClaimantToken, "application/pdf");
        return await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claim.ClaimId}/evidence",
            claim.ClaimantToken, new { evidenceType, mediaAssetId = mediaId });
    }

    private async Task AttachToAsync(ProviderApiTestHost host, string claimant, string claimId,
        HttpStatusCode expected)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf");
        var response = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType = "UTILITY_BILL", mediaAssetId = mediaId });
        Assert.Equal(expected, response.StatusCode);
    }

    private static Task<HttpResponseMessage> RemoveAsync(ProviderApiTestHost host, SubmittedClaim claim,
        Guid evidenceId) =>
        host.SendAsync(HttpMethod.Delete, $"/v1/provider/claims/{claim.ClaimId}/evidence/{evidenceId}",
            claim.ClaimantToken);

    private static Task<HttpResponseMessage> AppealAsync(ProviderApiTestHost host, SubmittedClaim claim,
        IReadOnlyList<Guid> evidenceIds) =>
        host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/appeals", claim.ClaimantToken,
            new { reason = Reason, evidenceIds });

    private static async Task<string> BodyOf(HttpResponseMessage response)
    {
        var problem = await ProviderApiTestHost.JsonAsync(response);
        return problem.GetProperty("code").GetString() + " " + problem.GetProperty("detail").GetString();
    }

    private async Task<Guid[]> AppealFilesAsync(SubmittedClaim claim)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<Guid[]>(
            "SELECT evidence_ids FROM provider.claim_appeals WHERE claim_id = @claimId", new { claim.ClaimId });
    }

    private async Task<int> AppealAuditFilesAsync(SubmittedClaim claim)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<int>("""
            SELECT (diff->>'count')::int FROM admin.audit_events
            WHERE action = 'CLAIM_APPEALED' AND target_id = @claimId
            """, new { claim.ClaimId });
    }

    private async Task<int> EvidenceCountAsync(Guid claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM provider.claim_evidence WHERE claim_id = @claimId", new { claimId });
    }
}
