using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider's side of <see cref="IClaimEvidenceHolds"/>: the claimant lock, and a read of its evidence.
/// </summary>
public sealed class ClaimEvidenceHolds : IClaimEvidenceHolds
{
    public Task LockOwnerAsync(DbConnection connection, DbTransaction transaction, Guid ownerUserId,
        CancellationToken ct) =>
        ProviderLocks.LockClaimantAsync((NpgsqlConnection)connection, (NpgsqlTransaction)transaction, ownerUserId, ct);

    public async Task<IReadOnlySet<Guid>> FindHeldAsync(DbConnection connection, DbTransaction transaction,
        IReadOnlyCollection<Guid> mediaAssetIds, CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT media_asset_id FROM provider.claim_evidence WHERE media_asset_id = ANY(@mediaAssetIds)
            """, new { mediaAssetIds = mediaAssetIds.ToArray() }, transaction, cancellationToken: ct)))
        .ToHashSet();
}
