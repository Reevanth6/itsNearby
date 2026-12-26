using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>Provider's answer to <see cref="IPersonalBusinesses"/>.</summary>
internal sealed class PersonalBusinesses(IProviderRoles roles) : IPersonalBusinesses
{
    /// <summary>More than anyone has of either; a cap, so the read stays bounded (CS-42).</summary>
    private const int MaxBusinesses = 500;

    public async Task<IReadOnlyList<Guid>> OwnAsync(DbConnection connection, DbTransaction transaction, Guid userId,
        CancellationToken ct)
    {
        var owned = (await roles.BusinessesWithRolesAsync(connection, transaction, userId, MaxBusinesses, ct))
            .Where(holding => holding.Role == ProviderRoleNames.Owner).Select(holding => holding.BusinessId);
        // The drafts the account's deletion scrubs (ClaimantDeletion), open or archived. A listing we seeded is never a
        // person's, whoever of our staff made it.
        var drafts = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM provider.businesses
            WHERE created_by = @userId AND source = 'FIRST_PARTY' AND publication_status IN ('DRAFT', 'ARCHIVED')
              AND verification_status <> ALL(@ending)
            ORDER BY created_at DESC, id DESC LIMIT @MaxBusinesses
            """, new { userId, ending = ProviderScope.CreatorEndingVerifications, MaxBusinesses }, transaction,
            cancellationToken: ct))).AsList();
        var draftsOfOthers = await roles.OwnedByOthersAsync(connection, transaction, userId, drafts, ct);
        return owned.Union(drafts.Except(draftsOfOthers)).ToList();
    }
}
