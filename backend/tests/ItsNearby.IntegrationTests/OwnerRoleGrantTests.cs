using System.Net;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 2: an approval's ProviderVerified makes the claimant OWNER, once, and never for an account on its way
/// out (design §7, architect review A-2, security review "role granted to a deleted account"). And the queue a
/// submitted claim lands in (security review S-2).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OwnerRoleGrantTests(PostgresFixture database) : IAsyncLifetime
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
    public async Task An_approved_claimant_becomes_owner_once()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        await steps.DecideAsync(moderator.Token, claim, Approve);
        var verified = await VerifiedEventAsync(claim.ClaimId);

        await DeliverAsync(verified);
        await DeliverAsync(verified);

        Assert.Equal(1, await steps.ScalarAsync<int>("""
            SELECT count(*) FROM identity.role_assignments
            WHERE user_id = @ClaimantId AND role = 'OWNER' AND status = 'ACTIVE'
              AND granted_reason = 'CLAIM_APPROVED' AND business_id = @business::uuid
            """, new { claim.ClaimantId, business = ClosedBusiness }));
        var (actor, diff) = await steps.AuditAsync("ROLE_GRANTED", claim.ClaimantId);
        Assert.Equal(moderator.UserId, actor);
        Assert.Contains("\"role\": \"OWNER\"", diff);
        Assert.Equal(1, await steps.AuditCountAsync("ROLE_GRANTED", claim.ClaimantId));
    }

    [Fact]
    public async Task An_account_being_deleted_gets_no_role()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        await steps.DecideAsync(moderator.Token, claim, Approve);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE identity.users SET status = 'DELETION_PENDING' WHERE id = @ClaimantId", claim);

        await DeliverAsync(await VerifiedEventAsync(claim.ClaimId));

        Assert.Equal(0, await steps.ScalarAsync<int>(
            "SELECT count(*) FROM identity.role_assignments WHERE user_id = @ClaimantId", claim));
        Assert.Equal(1, await steps.AuditCountAsync("ROLE_GRANT_SKIPPED", claim.ClaimantId));
    }

    [Fact]
    public async Task A_claim_routes_to_the_queue_its_risk_needs()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);

        var ownDraft = await steps.SubmittedDraftClaimAsync();
        var withPhone = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var queueAlone = await QueueOfAsync(steps, withPhone);
        var rival = await steps.SubmittedClaimAsync(withPhoneMatch: true);

        var ownListing = await steps.SubmittedOwnPublishedClaimAsync();

        await steps.ScalarAsync<int>("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now()
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId)
            RETURNING 1
            """, ownListing);

        Assert.Equal("STANDARD", await QueueOfAsync(steps, ownListing));
        Assert.Equal("HIGH_RISK", await QueueOfAsync(steps, ownDraft));
        Assert.Equal("STANDARD", queueAlone);
        Assert.Equal("CONFLICT", await QueueOfAsync(steps, withPhone));
        Assert.Equal("CONFLICT", await QueueOfAsync(steps, rival));
    }

    [Fact]
    public async Task A_claimant_who_deleted_their_account_first_is_not_approved()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        var payload = $"{{\"userId\":\"{claim.ClaimantId}\",\"requestId\":\"{Guid.CreateVersion7()}\"}}";
        var deletion = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountDeletionRequested, 1, "User",
            claim.ClaimantId, DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, claim.ClaimantId, payload);
        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log), deletion);

        var response = await steps.DecideAsync(moderator.Token, claim, Approve);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("WITHDRAWN", await steps.ClaimStatusAsync(claim.ClaimId));
        Assert.Equal("UNVERIFIED", await steps.ScalarAsync<string>(
            "SELECT verification_status FROM provider.businesses WHERE id = @id::uuid", new { id = ClosedBusiness }));
    }

    [Fact]
    public async Task An_unknown_owner_is_skipped_and_an_empty_event_refused()
    {
        var owner = Guid.CreateVersion7();
        var payload = $"{{\"businessId\":\"{ClosedBusiness}\",\"claimId\":\"{Guid.CreateVersion7()}\"," +
                      $"\"ownerUserId\":\"{owner}\",\"decidedByUserId\":\"{Guid.CreateVersion7()}\"}}";

        await DeliverAsync(EventOf(payload));
        var empty = await Record.ExceptionAsync(() => DeliverAsync(EventOf("null")));

        Assert.Equal(Jobs.DefaultQueue, new OwnerRoleGrant(new UuidV7Generator(), TestAudit.Log).Queue);
        Assert.IsType<InvalidOperationException>(empty);
        await using var host = new ProviderApiTestHost(database);
        Assert.Equal(1, await new VerificationSteps(host, database).AuditCountAsync("ROLE_GRANT_SKIPPED", owner));
    }

    private static IntegrationEvent EventOf(string payload) => new(Guid.CreateVersion7(), "ProviderVerified", 1,
        "Business", Guid.Parse(ClosedBusiness), DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, null, payload);

    private static Task<string> QueueOfAsync(VerificationSteps steps, SubmittedClaim claim) =>
        steps.ScalarAsync<string>("SELECT queue FROM provider.verification_cases WHERE id = @CaseId", claim);

    private async Task<IntegrationEvent> VerifiedEventAsync(Guid claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var row = await connection.QuerySingleAsync<(Guid Id, Guid AggregateId, Guid CorrelationId, string Payload)>("""
            SELECT id, aggregate_id, correlation_id, payload::text FROM platform.outbox_events
            WHERE type = 'ProviderVerified' AND payload->>'claimId' = @claim
            """, new { claim = claimId.ToString() });
        return new IntegrationEvent(row.Id, "ProviderVerified", 1, "Business", row.AggregateId,
            DateTimeOffset.UtcNow, row.CorrelationId, null, null, row.Payload);
    }

    private Task DeliverAsync(IntegrationEvent verified) =>
        DeliverAsync(new OwnerRoleGrant(new UuidV7Generator(), TestAudit.Log), verified);

    private async Task DeliverAsync(IEventConsumer consumer, IntegrationEvent verified)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(new EventDelivery(verified, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }
}
