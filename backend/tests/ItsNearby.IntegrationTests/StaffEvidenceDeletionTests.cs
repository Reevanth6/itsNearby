using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Provider;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-106 (DEC-128, API-90.2b): staff delete one file of a claim because it shows an Aadhaar number. Evidence index 0
/// is the GST certificate (a PDF with a reference), index 1 the storefront photo.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffEvidenceDeletionTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly object ShowsAadhaar = new { reasonCode = "SHOWS_AADHAAR" };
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
    public async Task A_file_is_deleted_once_audited_and_sent_to_media()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);

        var first = await DeleteFileAsync(host, steps, claim, 0, moderator.Token);
        var again = await DeleteFileAsync(host, steps, claim, 0, moderator.Token);
        var view = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", moderator.Token, new { });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var evidence = (await ProviderApiTestHost.JsonAsync(first)).GetProperty("evidence");
        Assert.Equal((true, "SHOWS_AADHAAR", false), StateOf(evidence, claim.EvidenceIds[0]));
        Assert.Equal((false, null, false), StateOf(evidence, claim.EvidenceIds[1]));
        Assert.Equal((false, true), (HasFile(evidence, claim.EvidenceIds[0]), HasFile(evidence, claim.EvidenceIds[1])));
        Assert.Equal("evidence_purged", await AuthTestHost.ErrorCodeOf(again));
        Assert.Equal(HttpStatusCode.Gone, view.StatusCode);
        var audit = await steps.AuditAsync("EVIDENCE_DELETED", claim.EvidenceIds[0]);
        Assert.Equal(moderator.UserId, audit.ActorId);
        Assert.Contains("\"kind\": \"GST_CERTIFICATE\"", audit.Diff);
        Assert.DoesNotContain(VerificationSteps.Gstin, audit.Diff);
        Assert.Equal("PRIVACY|SHOWS_AADHAAR", await steps.ScalarAsync<string>("""
            SELECT category || '|' || reason_code FROM admin.audit_events
            WHERE action = 'EVIDENCE_DELETED' AND target_id = @id
            """, new { id = claim.EvidenceIds[0] }));
        Assert.Equal(1, await steps.AuditCountAsync("EVIDENCE_DELETED", claim.EvidenceIds[0]));
        Assert.Equal([await MediaIdAsync(steps, claim.EvidenceIds[0])], await PurgedFilesAsync(steps, claim));
    }

    [Fact]
    public async Task A_retry_with_the_same_key_gets_the_first_answer()
    {
        // API-03: a lost answer is asked again with its key, and must not read as "someone else deleted it" (410).
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);
        var sameKey = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        Task<HttpResponseMessage> DeleteAsync() => host.SendAsync(HttpMethod.Post,
            $"{steps.EvidencePath(claim, 0)}/delete", moderator.Token, ShowsAadhaar, sameKey);

        var first = await DeleteAsync();
        var retry = await DeleteAsync();

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.StatusCode, retry.StatusCode));
        // The stored answer has other spaces, so the JSON is compared and not its text.
        Assert.True(JsonElement.DeepEquals(await ProviderApiTestHost.JsonAsync(first),
            await ProviderApiTestHost.JsonAsync(retry)));
        Assert.Equal(1, await steps.AuditCountAsync("EVIDENCE_DELETED", claim.EvidenceIds[0]));
    }

    [Fact]
    public async Task A_file_opened_days_ago_still_counts_as_opened()
    {
        // BUG-108: the record of an opening went after a day, when the same staff member next opened any file.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);
        await MakeViewsOlderAsync(claim.EvidenceIds[0], TimeSpan.FromDays(3));
        await OpenAsync(host, steps, claim, 1, moderator.Token);

        var deleted = await DeleteFileAsync(host, steps, claim, 0, moderator.Token);

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
    }

    [Fact]
    public async Task The_claimant_reads_that_the_file_was_deleted_and_why()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);
        await DeleteFileAsync(host, steps, claim, 0, moderator.Token);

        var page = await steps.JsonAsync(claim.ClaimantToken, $"/v1/provider/claims/{claim.ClaimId}");

        var files = page.GetProperty("evidence").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid());
        var deleted = files[claim.EvidenceIds[0]];
        Assert.Equal("SHOWS_AADHAAR", deleted.GetProperty("deletedReason").GetString());
        Assert.False(deleted.GetProperty("hasReference").GetBoolean());
        Assert.False(files[claim.EvidenceIds[1]].TryGetProperty("deletedReason", out _));
    }

    [Fact]
    public async Task Only_a_file_the_staff_member_has_opened_is_deleted_and_only_for_this_reason()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var other = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var colleague = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, colleague.Token);
        // A view that was never used showed nothing.
        await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", moderator.Token, new { });
        var phoneMatch = await steps.ScalarAsync<Guid>("""
            SELECT id FROM provider.claim_evidence WHERE claim_id = @ClaimId AND evidence_type = 'BUSINESS_PHONE_OTP'
            """, claim);

        var unopened = await DeleteFileAsync(host, steps, claim, 0, moderator.Token);
        var otherReason = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/delete", colleague.Token,
            new { reasonCode = "BLURRED" });
        var foreign = await host.PostAsync(
            $"{VerificationSteps.Cases}/{claim.CaseId}/evidence/{other.EvidenceIds[0]}/delete", colleague.Token,
            ShowsAadhaar);
        var noFile = await host.PostAsync($"{VerificationSteps.Cases}/{claim.CaseId}/evidence/{phoneMatch}/delete",
            colleague.Token, ShowsAadhaar);
        var byClaimant = await DeleteFileAsync(host, steps, claim, 0, claim.ClaimantToken);

        Assert.Equal("evidence_not_opened", await AuthTestHost.ErrorCodeOf(unopened));
        Assert.Equal(HttpStatusCode.BadRequest, otherReason.StatusCode);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (foreign.StatusCode, noFile.StatusCode));
        Assert.Equal(HttpStatusCode.Forbidden, byClaimant.StatusCode);
        Assert.Empty(await PurgedFilesAsync(steps, claim));
    }

    [Fact]
    public async Task Staff_who_are_part_of_the_case_cannot_delete_its_files()
    {
        // OPS-01: a rival on the staff could otherwise remove the papers of the claim against their own. The owner's
        // role comes after they opened the file, so the refusal is not for want of a view.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(asStaff: true);
        var rival = await steps.SubmittedClaimAsync(asStaff: true);
        var owner = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, owner.Token);
        await steps.GrantBusinessRoleAsync(owner.UserId, Guid.Parse(ClosedBusiness));

        foreach (var token in new[] { claim.ClaimantToken, rival.ClaimantToken, owner.Token })
            Assert.Equal("conflict_of_interest",
                await AuthTestHost.ErrorCodeOf(await DeleteFileAsync(host, steps, claim, 0, token)));
        Assert.Empty(await PurgedFilesAsync(steps, claim));
    }

    [Fact]
    public async Task A_claim_is_approved_only_once_another_paper_replaces_the_deleted_one()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);
        var versionBefore = await steps.ClaimVersionAsync(claim.ClaimId);
        await DeleteFileAsync(host, steps, claim, 0, moderator.Token);

        var approval = await steps.DecideAsync(moderator.Token, claim, Approve);
        var onTheOldPage = await steps.DecideAsync(moderator.Token, claim,
            new { decision = "REJECT", reasonCode = "MISMATCH", note = "The name is another shop's." }, versionBefore);
        var request = await steps.DecideAsync(moderator.Token, claim, new
        {
            decision = "REQUEST_INFO", reasonCode = "MORE_EVIDENCE_NEEDED", note = "Please send another paper."
        });
        await ReplyWithAsync(host, claim, "TRADE_LICENSE");
        var afterTheReply = await steps.DecideAsync(moderator.Token, claim, Approve);

        Assert.Equal("evidence_deleted", await AuthTestHost.ErrorCodeOf(approval));
        Assert.Equal(HttpStatusCode.PreconditionFailed, onTheOldPage.StatusCode);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (request.StatusCode, afterTheReply.StatusCode));
        Assert.Equal("APPROVED", await steps.ClaimStatusAsync(claim.ClaimId));
    }

    [Fact]
    public async Task A_work_photo_does_not_stand_in_for_a_shop_s_deleted_photo()
    {
        // ST-120: where a shop is on record, only a photo of it will do, for an approval as for a submission.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        await steps.ExecuteAsync("""
            INSERT INTO provider.claim_evidence (id, claim_id, evidence_type)
            VALUES (gen_random_uuid(), @ClaimId, 'WORK_PHOTO')
            """, new { claim.ClaimId });
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 1, moderator.Token);
        await DeleteFileAsync(host, steps, claim, 1, moderator.Token);

        var approval = await steps.DecideAsync(moderator.Token, claim, Approve);

        Assert.Equal("evidence_deleted", await AuthTestHost.ErrorCodeOf(approval));
    }

    [Fact]
    public async Task An_approved_claim_s_file_is_deleted_too()
    {
        // Papers are kept for 3 years after an approval (OD-11), so one may be noticed long after it.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        Assert.Equal(HttpStatusCode.OK, (await steps.DecideAsync(moderator.Token, claim, Approve)).StatusCode);
        await OpenAsync(host, steps, claim, 0, moderator.Token);

        var deleted = await DeleteFileAsync(host, steps, claim, 0, moderator.Token);

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal("APPROVED", await steps.ClaimStatusAsync(claim.ClaimId));
        Assert.Single(await PurgedFilesAsync(steps, claim));
    }

    [Fact]
    public async Task A_file_on_two_claims_goes_from_both()
    {
        // One copy left would keep the file, and a draft could still be sent in with it.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var mediaId = await MediaIdAsync(steps, claim.EvidenceIds[0]);
        var photoId = await MediaIdAsync(steps, claim.EvidenceIds[1]);
        var draftId = await DraftClaimWithAsync(host, claim.ClaimantToken, mediaId, photoId);
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);

        var deleted = await DeleteFileAsync(host, steps, claim, 0, moderator.Token);
        var submitted = await host.PostAsync($"/v1/provider/claims/{draftId}/submit", claim.ClaimantToken);

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(2, await steps.ScalarAsync<int>("""
            SELECT count(*) FROM provider.claim_evidence
            WHERE media_asset_id = @mediaId AND purge_reason = 'SHOWS_AADHAAR' AND reference_ciphertext IS NULL
            """, new { mediaId }));
        Assert.Equal([mediaId], await PurgedFilesAsync(steps, claim));
        Assert.Equal("evidence_required", await AuthTestHost.ErrorCodeOf(submitted));
    }

    [Fact]
    public async Task An_approval_that_waits_for_a_deletion_is_refused()
    {
        // CS-48: both wait for the claim row, the deletion first. The approval then finds the paper gone.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        await OpenAsync(host, steps, claim, 0, moderator.Token);
        await using var holder = await database.DataSource.OpenConnectionAsync();
        await using var hold = await holder.BeginTransactionAsync();
        await using (var command = holder.CreateCommand())
        {
            command.CommandText = "SELECT 1 FROM provider.claims WHERE id = $1 FOR UPDATE";
            command.Parameters.AddWithValue(claim.ClaimId);
            await command.ExecuteNonQueryAsync();
        }

        var deletion = DeleteFileAsync(host, steps, claim, 0, moderator.Token);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, 1));
        var approval = steps.DecideAsync(moderator.Token, claim, Approve);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, 2));
        await hold.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await deletion).StatusCode);
        Assert.Equal("evidence_deleted", await AuthTestHost.ErrorCodeOf(await approval));
        Assert.NotEqual("APPROVED", await steps.ClaimStatusAsync(claim.ClaimId));
    }

    [Fact]
    public async Task A_deletion_that_waits_for_the_claimant_to_take_the_file_back_finds_nothing()
    {
        // CS-48: both wait for the claimant's lock, the claimant's own removal (API-40.19b) first.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        var request = await steps.DecideAsync(moderator.Token, claim, new
        {
            decision = "REQUEST_INFO", reasonCode = "MORE_EVIDENCE_NEEDED", note = "Please send another paper."
        });
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claim.ClaimantToken, "application/pdf");
        await AttachAsync(host, claim.ClaimantToken, claim.ClaimId.ToString(), "TRADE_LICENSE", mediaId);
        var evidenceId = await steps.ScalarAsync<Guid>(
            "SELECT id FROM provider.claim_evidence WHERE claim_id = @ClaimId AND evidence_type = 'TRADE_LICENSE'",
            new { claim.ClaimId });
        await using var holder = await database.DataSource.OpenConnectionAsync();
        await using var hold = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT pg_advisory_xact_lock(@lockKind, hashtext(@claimant::text))",
            new { lockKind = ProviderLocks.ClaimantClaims, claimant = claim.ClaimantId }, hold);

        var removal = host.SendAsync(HttpMethod.Delete,
            $"/v1/provider/claims/{claim.ClaimId}/evidence/{evidenceId}", claim.ClaimantToken);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, 1));
        var deletion = host.PostAsync($"{steps.CasePath(claim)}/evidence/{evidenceId}/delete", moderator.Token,
            ShowsAadhaar);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, 2));
        await hold.CommitAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await removal).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await deletion).StatusCode);
        Assert.Empty(await PurgedFilesAsync(steps, claim));
    }

    private async Task MakeViewsOlderAsync(Guid evidenceId, TimeSpan by)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.evidence_views
            SET created_at = created_at - @by, expires_at = expires_at - @by, used_at = used_at - @by
            WHERE evidence_id = @evidenceId
            """, new { evidenceId, by });
    }

    private static async Task OpenAsync(ProviderApiTestHost host, VerificationSteps steps, SubmittedClaim claim,
        int index, string token)
    {
        var view = await host.PostAsync($"{steps.EvidencePath(claim, index)}/view", token, new { });
        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        var viewId = (await ProviderApiTestHost.JsonAsync(view)).GetProperty("viewId").GetGuid();
        var opened = await host.SendAsync(HttpMethod.Get,
            $"{steps.EvidencePath(claim, index)}/content?view={viewId}", token);
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
    }

    private static Task<HttpResponseMessage> DeleteFileAsync(ProviderApiTestHost host, VerificationSteps steps,
        SubmittedClaim claim, int index, string token) =>
        host.PostAsync($"{steps.EvidencePath(claim, index)}/delete", token, ShowsAadhaar);

    private async Task ReplyWithAsync(ProviderApiTestHost host, SubmittedClaim claim, string evidenceType)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claim.ClaimantToken, "application/pdf");
        await AttachAsync(host, claim.ClaimantToken, claim.ClaimId.ToString(), evidenceType, mediaId);
        var reply = await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/respond", claim.ClaimantToken,
            new { note = "Here is the licence." });
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
    }

    private static async Task<string> DraftClaimWithAsync(ProviderApiTestHost host, string token, Guid documentId,
        Guid photoId)
    {
        var businessId = await host.CreateDraftAsync(token, "Second Shop");
        var created = await host.ClaimAsync(token, businessId, "NEW_BUSINESS_VERIFICATION");
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetString()!;
        await AttachAsync(host, token, claimId, "GST_CERTIFICATE", documentId.ToString());
        await AttachAsync(host, token, claimId, "STOREFRONT_PHOTO", photoId.ToString());
        return claimId;
    }

    private static async Task AttachAsync(ProviderApiTestHost host, string token, string claimId,
        string evidenceType, string mediaAssetId)
    {
        var attached = await host.PostAsync($"/v1/provider/claims/{claimId}/evidence", token,
            new { evidenceType, mediaAssetId });
        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
    }

    private static bool HasFile(JsonElement evidence, Guid id) => evidence.EnumerateArray()
        .Single(file => file.GetProperty("id").GetGuid() == id).GetProperty("hasFile").GetBoolean();

    private static (bool IsPurged, string? Reason, bool HasReference) StateOf(JsonElement evidence, Guid id)
    {
        var item = evidence.EnumerateArray().Single(file => file.GetProperty("id").GetGuid() == id);
        var hasReference = item.GetProperty("hasReference").GetBoolean();
        return (item.GetProperty("isPurged").GetBoolean(), item.GetProperty("purgeReason").GetString(), hasReference);
    }

    private static Task<Guid> MediaIdAsync(VerificationSteps steps, Guid evidenceId) =>
        steps.ScalarAsync<Guid>("SELECT media_asset_id FROM provider.claim_evidence WHERE id = @evidenceId",
            new { evidenceId });

    /// <summary>The files that ClaimEvidencePurged names for this claimant, as often as it does.</summary>
    private static async Task<IReadOnlyList<Guid>> PurgedFilesAsync(VerificationSteps steps, SubmittedClaim claim)
    {
        var files = await steps.ScalarAsync<string>("""
            SELECT coalesce(string_agg(file, ','), '')
            FROM platform.outbox_events, jsonb_array_elements_text(payload->'mediaAssetIds') AS file
            WHERE type = 'ClaimEvidencePurged' AND payload->>'claimantUserId' = @claimant
            """, new { claimant = claim.ClaimantId.ToString() });
        return files.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
    }
}
