using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050 slice 2b: evidence on a claim and its submission (API-40.19, API-40.20, PROV-02, PROV-03.3, PROV-03.5,
/// DB-00.9; security review ST-050 S-1, S-3). "Closed Plumbing" is a published, unmanaged listing anyone may reclaim.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimEvidenceApiTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Gstin = "29ABCDE1234F1Z5";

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
    public async Task A_claim_with_a_document_and_a_storefront_photo_is_submitted_for_review()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);
        await AttachAsync(host, claimant, claimId, "GST_CERTIFICATE", "application/pdf", Gstin);
        await AttachAsync(host, claimant, claimId, "STOREFRONT_PHOTO", "image/png");

        var response = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Gstin, body); // the reference is never returned (design §6)
        var claim = JsonDocument.Parse(body).RootElement;
        Assert.Equal("SUBMITTED", claim.GetProperty("status").GetString());
        Assert.Equal(2, claim.GetProperty("evidence").GetArrayLength());
        Assert.True(claim.GetProperty("evidence")[0].GetProperty("hasReference").GetBoolean());
        Assert.Equal(["DRAFT", "SUBMITTED"],
            claim.GetProperty("history").EnumerateArray().Select(entry => entry.GetProperty("status").GetString()));
        var review = await CaseOfAsync(claimId);
        Assert.Equal("STANDARD", review.Queue);
        Assert.True(review.SlaDueAt > DateTime.UtcNow.AddDays(2.9));
        Assert.Equal(1, await SubmittedEventsAsync(claimId));
    }

    [Fact]
    public async Task A_gstin_is_stored_encrypted_and_bound_to_its_row()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);
        var evidenceId = Guid.Parse(
            await AttachAsync(host, claimant, claimId, "GST_CERTIFICATE", "application/pdf", " 29abcde1234f1z5 "));

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var stored = await connection.QuerySingleAsync<(byte[] Ciphertext, short KeyVersion)>(
            "SELECT reference_ciphertext, key_version FROM provider.claim_evidence WHERE id = @evidenceId",
            new { evidenceId });
        var encryptor = host.Auth.Services.GetRequiredService<FieldEncryptor>();
        var value = new EncryptedValue(stored.Ciphertext, stored.KeyVersion);

        Assert.Equal(Gstin, encryptor.Decrypt(value, ClaimEvidenceService.ReferenceAssociatedData(evidenceId)));
        Assert.ThrowsAny<CryptographicException>(() =>
            encryptor.Decrypt(value, ClaimEvidenceService.ReferenceAssociatedData(Guid.NewGuid())));
    }

    [Fact]
    public async Task A_claim_without_the_evidence_it_needs_is_not_submitted()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);

        var bare = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant);
        await AttachAsync(host, claimant, claimId, "UTILITY_BILL", "application/pdf");
        var documentOnly = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant);

        Assert.Equal("evidence_required", await AuthTestHost.ErrorCodeOf(bare));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, documentOnly.StatusCode);
        Assert.Equal("evidence_required", await AuthTestHost.ErrorCodeOf(documentOnly));
    }

    [Fact]
    public async Task Claims_on_one_business_are_grouped_and_queued_as_a_conflict()
    {
        await using var host = new ProviderApiTestHost(database);
        var claims = new List<string>();
        for (var claimant = 0; claimant < 3; claimant++)
        {
            var accessToken = await host.SignInAsync();
            var claimId = await ReadyClaimAsync(host, accessToken, ClosedBusiness);
            Assert.Equal(HttpStatusCode.OK,
                (await host.PostAsync($"/v1/provider/claims/{claimId}/submit", accessToken)).StatusCode);
            claims.Add(claimId);
        }

        var groups = await Task.WhenAll(claims.Select(GroupOfAsync));
        Assert.Equal(4, await VersionOfAsync(claims[0])); // submitted, then joined twice: If-Match sees each change
        var cases = await Task.WhenAll(claims.Select(CaseOfAsync));
        Assert.NotNull(groups[0]);
        Assert.All(groups, group => Assert.Equal(groups[0], group)); // PROV-03.3
        Assert.All(cases, review => Assert.Equal("CONFLICT", review.Queue));
    }

    [Fact]
    public async Task Two_claims_submitted_at_once_still_share_a_group()
    {
        await using var host = new ProviderApiTestHost(database);
        var first = await host.SignInAsync();
        var second = await host.SignInAsync();
        var firstClaim = await ReadyClaimAsync(host, first, ClosedBusiness);
        var secondClaim = await ReadyClaimAsync(host, second, ClosedBusiness);
        await using var gate = await database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT pg_advisory_xact_lock(@lockKind, hashtext(@business))",
            new { lockKind = ProviderLocks.BusinessClaims, business = ClosedBusiness }, held);

        // CS-48: both submits wait on the business lock, so they really overlap; then it orders them.
        var submits = Task.WhenAll(
            host.PostAsync($"/v1/provider/claims/{firstClaim}/submit", first),
            host.PostAsync($"/v1/provider/claims/{secondClaim}/submit", second));
        Assert.True(await BlockedByAsync(gate.ProcessID, waiting: 2));
        await held.RollbackAsync();
        var answers = await submits;

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        Assert.NotNull(await GroupOfAsync(firstClaim));
        Assert.Equal(await GroupOfAsync(firstClaim), await GroupOfAsync(secondClaim));
        Assert.Equal("CONFLICT", (await CaseOfAsync(firstClaim)).Queue);
        Assert.Equal("CONFLICT", (await CaseOfAsync(secondClaim)).Queue);
    }

    [Fact]
    public async Task A_claim_is_submitted_once_and_only_by_its_claimant()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var claimId = await ReadyClaimAsync(host, claimant, ClosedBusiness);

        var byStranger = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", stranger);
        var first = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant);
        var again = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant);
        var lateEvidence = await AttachRawAsync(host, claimant, claimId, "TRADE_LICENSE",
            await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf"));

        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode); // API-04.2
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, lateEvidence.StatusCode);
        Assert.Equal(1, await SubmittedEventsAsync(claimId));
    }

    [Theory]
    [InlineData("PASSPORT", true, null, HttpStatusCode.BadRequest)]
    [InlineData(null, true, null, HttpStatusCode.BadRequest)]
    [InlineData("BUSINESS_PHONE_OTP", true, null, HttpStatusCode.BadRequest)]
    [InlineData("TRADE_LICENSE", false, null, HttpStatusCode.BadRequest)]
    [InlineData("STOREFRONT_PHOTO", true, Gstin, HttpStatusCode.BadRequest)]
    [InlineData("GST_CERTIFICATE", true, "29ABCDE1234F1Z", HttpStatusCode.BadRequest)]
    public async Task Evidence_outside_the_rules_is_refused(string? evidenceType, bool hasFile, string? reference,
        HttpStatusCode expected)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf");

        var response = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType, mediaAssetId = hasFile ? mediaId : null, reference });

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Only_a_clean_file_of_the_right_kind_is_attached()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);

        var pdfAsPhoto = await AttachRawAsync(host, claimant, claimId, "STOREFRONT_PHOTO",
            await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf"));
        var unscanned = await AttachRawAsync(host, claimant, claimId, "UTILITY_BILL",
            await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf", isScanned: false));

        Assert.Equal("evidence_not_ready", await AuthTestHost.ErrorCodeOf(pdfAsPhoto));
        Assert.Equal("evidence_not_ready", await AuthTestHost.ErrorCodeOf(unscanned));
    }

    [Fact]
    public async Task Someone_elses_file_or_claim_is_not_found()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);
        var strangersFile = await EvidenceFiles.UploadAsync(host, database, stranger, "application/pdf");
        var claimantsFile = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf");

        var theirFile = await AttachRawAsync(host, claimant, claimId, "UTILITY_BILL", strangersFile);
        var theirClaim = await AttachRawAsync(host, stranger, claimId, "UTILITY_BILL", strangersFile);
        var noClaim = await AttachRawAsync(host, claimant, Guid.NewGuid().ToString(), "UTILITY_BILL", claimantsFile);

        Assert.Equal(HttpStatusCode.NotFound, theirFile.StatusCode); // API-04.2
        Assert.Equal(HttpStatusCode.NotFound, theirClaim.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noClaim.StatusCode);
    }

    [Fact]
    public async Task A_file_is_attached_once_and_a_claim_holds_five()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);
        var files = new List<string>();
        for (var file = 0; file < 6; file++)
            files.Add(await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf"));
        for (var file = 0; file < 5; file++)
            Assert.Equal(HttpStatusCode.Created,
                (await AttachRawAsync(host, claimant, claimId, "UTILITY_BILL", files[file])).StatusCode);

        var sameFile = await AttachRawAsync(host, claimant, claimId, "UTILITY_BILL", files[0]);
        var sixth = await AttachRawAsync(host, claimant, claimId, "UTILITY_BILL", files[5]);

        Assert.Equal(HttpStatusCode.Conflict, sameFile.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, sixth.StatusCode);
    }

    [Fact]
    public async Task Two_attaches_at_once_still_stop_at_five()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness);
        for (var file = 0; file < 4; file++)
            await AttachAsync(host, claimant, claimId, "UTILITY_BILL", "application/pdf");
        var fifth = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf");
        var sixth = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf");
        await using var gate = await database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @id FOR UPDATE",
            new { id = Guid.Parse(claimId) }, held);

        // CS-48: both attaches wait on the claim row, so they really overlap; then the count holds.
        var attaches = Task.WhenAll(
            AttachRawAsync(host, claimant, claimId, "UTILITY_BILL", fifth),
            AttachRawAsync(host, claimant, claimId, "UTILITY_BILL", sixth));
        Assert.True(await BlockedByAsync(gate.ProcessID, waiting: 2));
        await held.RollbackAsync();
        var answers = await attaches;

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict],
            answers.Select(answer => answer.StatusCode).Order());
    }

    /// <summary>
    /// True once this many backends wait behind the given one, directly or behind another waiter (a second row-lock
    /// waiter is blocked by the first); false after 20 s.
    /// </summary>
    private async Task<bool> BlockedByAsync(int blockerProcessId, int waiting)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        for (var deadline = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < deadline;)
        {
            if (await connection.ExecuteScalarAsync<int>(
                    """
                    WITH RECURSIVE waiters(pid) AS (
                      SELECT pid FROM pg_stat_activity WHERE @blockerProcessId = ANY(pg_blocking_pids(pid))
                      UNION
                      SELECT activity.pid FROM pg_stat_activity activity
                      JOIN waiters ON waiters.pid = ANY(pg_blocking_pids(activity.pid)))
                    SELECT count(*) FROM waiters
                    """,
                    new { blockerProcessId }) >= waiting)
                return true;
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }
        return false;
    }

    private async Task<string> ReadyClaimAsync(ProviderApiTestHost host, string claimant, string businessId)
    {
        var claimId = await ClaimIdAsync(host, claimant, businessId);
        await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await AttachAsync(host, claimant, claimId, "STOREFRONT_PHOTO", "image/png");
        return claimId;
    }

    private async Task<string> AttachAsync(ProviderApiTestHost host, string claimant, string claimId,
        string evidenceType, string mimeType, string? reference = null)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, mimeType);
        var response = await AttachRawAsync(host, claimant, claimId, evidenceType, mediaId, reference);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }

    private static Task<HttpResponseMessage> AttachRawAsync(ProviderApiTestHost host, string claimant,
        string claimId, string evidenceType, string mediaId, string? reference = null) =>
        host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType, mediaAssetId = mediaId, reference });

    private static async Task<string> ClaimIdAsync(ProviderApiTestHost host, string claimant, string businessId)
    {
        var response = await host.ClaimAsync(claimant, businessId, "RECLAIM_UNMANAGED");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }

    private async Task<Guid?> GroupOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid?>(
            "SELECT conflict_group_id FROM provider.claims WHERE id = @id", new { id = Guid.Parse(claimId) });
    }

    private async Task<int> VersionOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT version FROM provider.claims WHERE id = @id", new { id = Guid.Parse(claimId) });
    }

    private async Task<(string Queue, DateTime SlaDueAt)> CaseOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(string, DateTime)>(
            "SELECT queue, sla_due_at FROM provider.verification_cases WHERE claim_id = @id",
            new { id = Guid.Parse(claimId) });
    }

    private async Task<int> SubmittedEventsAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM platform.outbox_events WHERE type = 'ClaimSubmitted' AND aggregate_id = @id",
            new { id = Guid.Parse(claimId) });
    }
}
