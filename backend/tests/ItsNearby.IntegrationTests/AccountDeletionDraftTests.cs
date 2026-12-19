using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Security code review C-4 of ST-060 (EVT-04, security review S-13): when an account is deleted, the drafts it
/// created are archived by the creator rule's own condition, so a business ever VERIFIED, or REVOKED since, is no
/// longer its creator's to archive. <c>ClaimRetentionTests</c> covers the rest of the deletion.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountDeletionDraftTests(PostgresFixture database)
{
    private static readonly JsonSerializerOptions OutboxJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task A_deleted_account_archives_only_the_drafts_the_creator_rule_still_gives_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsUserAsync();
        var open = Guid.Parse(await host.CreateDraftAsync(creator.Token, "Kaveri Tailors"));
        var revoked = Guid.Parse(await host.CreateDraftAsync(creator.Token, "Tunga Tailors"));
        var verified = Guid.Parse(await host.CreateDraftAsync(creator.Token, "Bhadra Tailors"));
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @revoked;
                UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @verified;
                """, new { revoked, verified });

        await DeliverDeletionAsync(creator.UserId);

        Assert.Equal("ARCHIVED", await PublicationOfAsync(open));
        Assert.Equal(("DRAFT", "DRAFT"), (await PublicationOfAsync(revoked), await PublicationOfAsync(verified)));
    }

    private async Task DeliverDeletionAsync(Guid userId)
    {
        var requested = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountDeletionRequested, 1, "User",
            userId, DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, userId,
            JsonSerializer.Serialize(new AccountDeletionRequestedPayload(userId, Guid.CreateVersion7()), OutboxJson));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log).HandleAsync(
            new EventDelivery(requested, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<string> PublicationOfAsync(Guid businessId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT publication_status FROM provider.businesses WHERE id = @businessId", new { businessId }) ?? "";
    }
}
