using System.Net;
using Dapper;
using ItsNearby.Modules.Provider;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice f0 (design §28.1 A9): API-40.19b, a claimant takes back a file attached by mistake while the claim
/// is a DRAFT, or one added since an information request; never a file staff opened, never another person's.
/// "Closed Plumbing" is a published, unmanaged listing anyone may reclaim.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimEvidenceRemovalTests(PostgresFixture database) : IAsyncLifetime
{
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
    public async Task A_draft_s_file_is_removed_once_and_audited()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var kept = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        var removed = await AttachAsync(host, claimant, claimId, "UTILITY_BILL", "application/pdf");

        var first = await RemoveAsync(host, claimant, claimId, removed);
        var again = await RemoveAsync(host, claimant, claimId, removed);
        var claim = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/claims/{claimId}", claimant));

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NotFound), (first.StatusCode, again.StatusCode));
        Assert.Equal([kept], claim.GetProperty("evidence").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString()));
        Assert.Equal(["EVIDENCE_ATTACHED OWNERSHIP USER", "EVIDENCE_REMOVED OWNERSHIP USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, removed));
    }

    [Fact]
    public async Task Another_person_s_claim_or_an_unknown_file_is_not_found()
    {
        // API-04.2: another claimant's ids answer as unknown ones do.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var evidenceId = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        var otherClaimId = await ClaimIdAsync(host, await host.SignInAsync(), isOnOwnDraft: true);

        var stranger = await RemoveAsync(host, await host.SignInAsync(), claimId, evidenceId);
        var unknown = await RemoveAsync(host, claimant, claimId, Guid.NewGuid().ToString());
        var wrongClaim = await RemoveAsync(host, claimant, otherClaimId, evidenceId);

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound],
            new[] { stranger, unknown, wrongClaim }.Select(response => response.StatusCode));
        Assert.Equal(1, await EvidenceCountAsync(claimId));
    }

    [Fact]
    public async Task A_file_named_through_the_claimant_s_other_claim_or_purged_is_not_found()
    {
        // Security ST-053 S-44: the file must belong to the claim in the path, even when both claims are the caller's.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var evidenceId = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        var ownOtherClaimId = await ClaimIdAsync(host, claimant, isOnOwnDraft: true);
        var purged = await AttachAsync(host, claimant, claimId, "UTILITY_BILL", "application/pdf");
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE provider.claim_evidence SET purged_at = now() WHERE id = @id",
                new { id = Guid.Parse(purged) });

        var throughOtherClaim = await RemoveAsync(host, claimant, ownOtherClaimId, evidenceId);
        var purgedRemoval = await RemoveAsync(host, claimant, claimId, purged);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            (throughOtherClaim.StatusCode, purgedRemoval.StatusCode));
        Assert.Equal(2, await EvidenceCountAsync(claimId));
    }

    [Fact]
    public async Task A_removal_waits_for_a_staff_view_in_flight_and_then_keeps_the_file()
    {
        // Security ST-053 S-39: the view holds the row FOR SHARE until it commits, as EvidenceViewer does; the
        // removal waits, then sees the committed view.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var evidenceId = Guid.Parse(await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf"));
        await using var viewer = await database.DataSource.OpenConnectionAsync();
        await using var view = await viewer.BeginTransactionAsync();
        await viewer.ExecuteAsync("""
            SELECT 1 FROM provider.claim_evidence WHERE id = @evidenceId FOR SHARE;
            INSERT INTO provider.evidence_views (id, evidence_id, staff_user_id, session_id, created_at, expires_at)
            VALUES (gen_random_uuid(), @evidenceId, gen_random_uuid(), gen_random_uuid(), now(),
                    now() + interval '1 minute');
            """, new { evidenceId }, view);

        var removal = RemoveAsync(host, claimant, claimId, evidenceId.ToString());
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, viewer.ProcessID));
        await view.CommitAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await removal).StatusCode);
        Assert.Equal(1, await EvidenceCountAsync(claimId));
    }

    [Fact]
    public async Task A_submitted_claim_s_files_stay()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var evidenceId = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await AttachAsync(host, claimant, claimId, "STOREFRONT_PHOTO", "image/png");
        Assert.Equal(HttpStatusCode.OK,
            (await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant)).StatusCode);

        var response = await RemoveAsync(host, claimant, claimId, evidenceId);

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(response));
        Assert.Equal(2, await EvidenceCountAsync(claimId));
    }

    [Fact]
    public async Task Asked_for_more_only_a_file_added_since_the_request_is_removed()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var before = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await RequestInfoAsync(claimId);
        // No test clock moves here: the request and both attach times are the database's (architect hook review).
        var since = await AttachAsync(host, claimant, claimId, "UTILITY_BILL", "application/pdf");

        var old = await RemoveAsync(host, claimant, claimId, before);
        var added = await RemoveAsync(host, claimant, claimId, since);

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(old));
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
        Assert.Equal(1, await EvidenceCountAsync(claimId));
    }

    [Fact]
    public async Task A_file_whose_attach_waited_out_a_request_counts_as_added_since_it()
    {
        // Architect hook review of f0: the attach's transaction starts, waits on the claimant lock, and a request
        // is written meanwhile. Its time is taken after the wait (clock_timestamp), so it falls after the request.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsUserAsync();
        var claimId = await ClaimIdAsync(host, claimant.Token);
        await RequestInfoAsync(claimId);
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant.Token, "application/pdf");
        await using var gate = await database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT pg_advisory_xact_lock(@lockKind, hashtext(@claimant::text))",
            new { lockKind = ProviderLocks.ClaimantClaims, claimant = claimant.UserId }, held);

        var attach = host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant.Token,
            new { evidenceType = "UTILITY_BILL", mediaAssetId = mediaId });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, gate.ProcessID, waiting: 1));
        await RequestInfoAsync(claimId, fromStatus: "INFO_REQUESTED");
        await held.RollbackAsync();
        var attached = await attach;
        var evidenceId = (await ProviderApiTestHost.JsonAsync(attached)).GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        var removal = await RemoveAsync(host, claimant.Token, claimId, evidenceId);
        Assert.Equal(HttpStatusCode.NoContent, removal.StatusCode);
    }

    [Fact]
    public async Task A_file_staff_opened_stays()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var evidenceId = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                INSERT INTO provider.evidence_views (id, evidence_id, staff_user_id, session_id, created_at, expires_at)
                VALUES (gen_random_uuid(), @evidenceId, gen_random_uuid(), gen_random_uuid(), now(),
                        now() + interval '1 minute')
                """, new { evidenceId = Guid.Parse(evidenceId) });

        var response = await RemoveAsync(host, claimant, claimId, evidenceId);

        Assert.Equal((HttpStatusCode.Conflict, "conflict"),
            (response.StatusCode, await AuthTestHost.ErrorCodeOf(response)));
        Assert.Equal(1, await EvidenceCountAsync(claimId));
    }

    [Fact]
    public async Task A_removal_and_a_submit_at_once_never_submit_without_the_file()
    {
        // CS-48: the claim row orders them. Either the submit wins and the file stays, or the removal wins and the
        // submit finds the document missing.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant);
        var document = await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await AttachAsync(host, claimant, claimId, "STOREFRONT_PHOTO", "image/png");

        var (removal, submit) = (RemoveAsync(host, claimant, claimId, document),
            host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant));
        await Task.WhenAll(removal, submit);

        var outcome = ((await removal).StatusCode, (await submit).StatusCode, await EvidenceCountAsync(claimId));
        Assert.Contains(outcome, new[]
        {
            (HttpStatusCode.UnprocessableEntity, HttpStatusCode.OK, 2),
            (HttpStatusCode.NoContent, HttpStatusCode.UnprocessableEntity, 1)
        });
    }

    private static Task<HttpResponseMessage> RemoveAsync(ProviderApiTestHost host, string claimant, string claimId,
        string evidenceId) =>
        host.SendAsync(HttpMethod.Delete, $"/v1/provider/claims/{claimId}/evidence/{evidenceId}", claimant);

    private async Task<string> AttachAsync(ProviderApiTestHost host, string claimant, string claimId,
        string evidenceType, string mimeType)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, mimeType);
        var response = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType, mediaAssetId = mediaId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }

    /// <summary>A claim on Closed Plumbing, or on a draft the claimant creates for it.</summary>
    private static async Task<string> ClaimIdAsync(ProviderApiTestHost host, string claimant,
        bool isOnOwnDraft = false)
    {
        var businessId = isOnOwnDraft ? await host.CreateDraftAsync(claimant) : ClosedBusiness;
        var response = await host.ClaimAsync(claimant, businessId, null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }

    /// <summary>Stands in for the moderator's request (ST-052), on the database clock as the decision's is.</summary>
    private async Task RequestInfoAsync(string claimId, string fromStatus = "DRAFT")
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.claims SET status = 'INFO_REQUESTED', decision_note = 'A clearer licence, please.'
            WHERE id = @id;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, occurred_at)
            VALUES (gen_random_uuid(), @id, @fromStatus, 'INFO_REQUESTED', now());
            """, new { id = Guid.Parse(claimId), fromStatus });
    }

    private async Task<int> EvidenceCountAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM provider.claim_evidence WHERE claim_id = @id", new { id = Guid.Parse(claimId) });
    }
}
