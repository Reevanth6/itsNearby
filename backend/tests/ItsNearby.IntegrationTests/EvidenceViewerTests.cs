using System.Net;
using Dapper;
using ItsNearby.Adapters.Fakes;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 1: the staff evidence viewer (UX-AD-04, OPS-01.2; design §5; security review ST-052 S-1, S-3).
/// Evidence index 0 is the GST certificate (a PDF with a reference), index 1 the storefront photo.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EvidenceViewerTests(PostgresFixture database) : IAsyncLifetime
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
    public async Task A_view_streams_the_file_once_through_the_api_and_is_audited()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();

        var view = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", moderator.Token, new { });
        var viewId = (await ProviderApiTestHost.JsonAsync(view)).GetProperty("viewId").GetGuid();
        var content = await OpenAsync(host, steps, claim, viewId, moderator.Token);
        var again = await OpenAsync(host, steps, claim, viewId, moderator.Token);

        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        Assert.DoesNotContain("http", await view.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
        Assert.Equal(EvidenceFiles.Pdf, await content.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", content.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", content.Headers.CacheControl?.ToString());
        Assert.Equal("inline", content.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("nosniff", content.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.StartsWith("sandbox", content.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        var audit = await steps.AuditAsync("EVIDENCE_VIEWED", claim.EvidenceIds[0]);
        Assert.Equal(moderator.UserId, audit.ActorId);
        Assert.Contains("\"reveal\": \"FILE\"", audit.Diff);
        Assert.Contains("\"kind\": \"GST_CERTIFICATE\"", audit.Diff);
    }

    [Fact]
    public async Task A_view_works_only_for_its_staff_member_session_and_minute()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var otherSession = await steps.SecondSessionAsync(moderator);
        var colleague = await steps.StaffAsync();
        var first = await ViewIdAsync(host, steps, claim, moderator.Token);
        var second = await ViewIdAsync(host, steps, claim, moderator.Token);

        var fromOtherSession = await OpenAsync(host, steps, claim, first, otherSession);
        var fromColleague = await OpenAsync(host, steps, claim, first, colleague.Token);
        host.Auth.Clock.Advance(TimeSpan.FromSeconds(61));
        var late = await OpenAsync(host, steps, claim, second, moderator.Token);

        Assert.Equal(HttpStatusCode.NotFound, fromOtherSession.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fromColleague.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, late.StatusCode);
    }

    [Fact]
    public async Task Revealing_the_reference_is_audited_and_only_a_document_has_one()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();

        var reference = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", moderator.Token,
            new { reveal = "reference" });
        var photoReference = await host.PostAsync($"{steps.EvidencePath(claim, 1)}/view", moderator.Token,
            new { reveal = "reference" });
        var unknown = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", moderator.Token,
            new { reveal = "phone" });

        Assert.Equal(VerificationSteps.Gstin,
            (await ProviderApiTestHost.JsonAsync(reference)).GetProperty("reference").GetString());
        Assert.Contains("\"reveal\": \"REFERENCE\"",
            (await steps.AuditAsync("EVIDENCE_VIEWED", claim.EvidenceIds[0])).Diff);
        Assert.Equal(HttpStatusCode.NotFound, photoReference.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(0, await steps.AuditCountAsync("EVIDENCE_VIEWED", claim.EvidenceIds[1]));
    }

    [Fact]
    public async Task Staff_who_are_part_of_the_case_cannot_view_its_evidence()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(asStaff: true);
        var rival = await steps.SubmittedClaimAsync(asStaff: true);
        var owner = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(owner.UserId, Guid.Parse(ClosedBusiness));

        var byClaimant = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", claim.ClaimantToken, new { });
        var byRival = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", rival.ClaimantToken, new { });
        var byOwner = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", owner.Token, new { });

        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byClaimant));
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byRival));
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byOwner));
        Assert.Equal(0, await steps.AuditCountAsync("EVIDENCE_VIEWED", claim.EvidenceIds[0]));
    }

    [Fact]
    public async Task Deleting_evidence_deletes_its_views()
    {
        // Migration 0047: a view is a one-use token, so a later hard delete of evidence (DB-01.4) takes it along.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var viewId = await ViewIdAsync(host, steps, claim, moderator.Token);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("DELETE FROM provider.claim_evidence WHERE id = @id",
            new { id = claim.EvidenceIds[0] });

        Assert.False(await connection.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM provider.evidence_views WHERE id = @viewId)", new { viewId }));
    }

    [Fact]
    public async Task Purged_or_foreign_evidence_is_not_shown()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var other = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await PurgeAsync(claim.EvidenceIds[1]);

        var purged = await host.PostAsync($"{steps.EvidencePath(claim, 1)}/view", moderator.Token, new { });
        var foreign = await host.PostAsync(
            $"{VerificationSteps.Cases}/{claim.CaseId}/evidence/{other.EvidenceIds[0]}/view", moderator.Token,
            new { });

        Assert.Equal(HttpStatusCode.Gone, purged.StatusCode);
        Assert.Equal("evidence_purged", await AuthTestHost.ErrorCodeOf(purged));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    }

    [Fact]
    public async Task A_staff_member_opens_at_most_the_hours_limit_of_evidence()
    {
        await using var host = new ProviderApiTestHost(database,
            new Dictionary<string, string?> { ["Provider:Claims:EvidenceViewsPerHour"] = "2" });
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var colleague = await steps.StaffAsync();
        var path = $"{steps.EvidencePath(claim, 0)}/view";

        var first = await host.PostAsync(path, moderator.Token, new { reveal = "reference" });
        var second = await host.PostAsync(path, moderator.Token, new { });
        var third = await host.PostAsync(path, moderator.Token, new { });
        var colleagues = await host.PostAsync(path, colleague.Token, new { });
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(61));
        // An hour idle ends a staff verification (UX-AD-01); the staff member verifies again.
        await StaffFactorSteps.VerifiedAsync(database.DataSource, moderator.UserId, host.Auth.Clock.UtcNow);
        var nextHour = await host.PostAsync(path, moderator.Token, new { });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal(HttpStatusCode.OK, colleagues.StatusCode);
        Assert.Equal(HttpStatusCode.OK, nextHour.StatusCode);
        Assert.Equal(4, await steps.AuditCountAsync("EVIDENCE_VIEWED", claim.EvidenceIds[0]));
    }

    [Fact]
    public async Task A_file_deleted_from_media_or_storage_is_not_shown()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var deletedRow = await steps.SubmittedClaimAsync();
        var missingObject = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var firstView = await ViewIdAsync(host, steps, deletedRow, moderator.Token);
        var secondView = await ViewIdAsync(host, steps, missingObject, moderator.Token);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            await connection.ExecuteAsync("""
                UPDATE media.media_assets SET deleted_at = now()
                WHERE id = (SELECT media_asset_id FROM provider.claim_evidence WHERE id = @evidenceId)
                """, new { evidenceId = deletedRow.EvidenceIds[0] });
            var key = await connection.ExecuteScalarAsync<string>("""
                SELECT asset.original_object_key FROM media.media_assets asset
                JOIN provider.claim_evidence evidence ON evidence.media_asset_id = asset.id
                WHERE evidence.id = @evidenceId
                """, new { evidenceId = missingObject.EvidenceIds[0] });
            await host.Auth.Services.GetRequiredService<FakeObjectStorage>().DeleteAsync(key!, CancellationToken.None);
        }

        var fromDeletedRow = await OpenAsync(host, steps, deletedRow, firstView, moderator.Token);
        var fromMissingObject = await OpenAsync(host, steps, missingObject, secondView, moderator.Token);

        Assert.Equal(HttpStatusCode.NotFound, fromDeletedRow.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fromMissingObject.StatusCode);
    }

    [Fact]
    public async Task A_view_waits_for_a_removal_in_flight_and_then_finds_nothing()
    {
        // Security ST-053 S-39: the claimant's removal (API-40.19b) commits first; the view, holding the row
        // FOR SHARE, waits for it and answers 404, never a 500 from inserting a view of a deleted row.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await using var remover = await database.DataSource.OpenConnectionAsync();
        await using var removal = await remover.BeginTransactionAsync();
        await remover.ExecuteAsync("DELETE FROM provider.claim_evidence WHERE id = @evidenceId",
            new { evidenceId = claim.EvidenceIds[0] }, removal);

        var view = host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", moderator.Token, new { });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, remover.ProcessID));
        await removal.CommitAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await view).StatusCode);
    }

    private static async Task<Guid> ViewIdAsync(ProviderApiTestHost host, VerificationSteps steps,
        SubmittedClaim claim, string token)
    {
        var view = await host.PostAsync($"{steps.EvidencePath(claim, 0)}/view", token, new { });
        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(view)).GetProperty("viewId").GetGuid();
    }

    private static Task<HttpResponseMessage> OpenAsync(ProviderApiTestHost host, VerificationSteps steps,
        SubmittedClaim claim, Guid viewId, string token) =>
        host.SendAsync(HttpMethod.Get, $"{steps.EvidencePath(claim, 0)}/content?view={viewId}", token);

    private async Task PurgeAsync(Guid evidenceId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE provider.claim_evidence SET purged_at = now() WHERE id = @evidenceId",
            new { evidenceId });
    }
}
