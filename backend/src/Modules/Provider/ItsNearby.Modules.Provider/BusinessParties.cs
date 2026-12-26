using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// OPS-01's conflict of interest for a staff member and a business (ST-081 design §2): a role on it now or
/// ever, having created it, or a claim on it in any status, as a rejected claimant has a reason to see it gone.
/// </summary>
public sealed class BusinessParties(IStaffQueries staff) : IBusinessParties
{
    public async Task<IReadOnlySet<Guid>> BusinessesOfAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, CancellationToken ct)
    {
        var held = await staff.BusinessesEverHeldAsync(connection, transaction, userId, ct);
        var made = await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM provider.businesses WHERE created_by = @userId
            UNION SELECT business_id FROM provider.claims WHERE claimant_user_id = @userId
            """, new { userId }, transaction, cancellationToken: ct));
        return held.Concat(made).ToHashSet();
    }

    public async Task<bool> IsPartyAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct) =>
        await staff.HasHeldBusinessRoleAsync(connection, transaction, userId, businessId, ct)
        || await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.businesses WHERE id = @businessId AND created_by = @userId)
                OR EXISTS (SELECT 1 FROM provider.claims
                           WHERE business_id = @businessId AND claimant_user_id = @userId)
            """, new { businessId, userId }, transaction, cancellationToken: ct));
}

/// <summary>Provider's answer to <see cref="IUserBusinesses"/>, from its own tables.</summary>
internal sealed class UserBusinesses : IUserBusinesses
{
    public async Task<IReadOnlyList<UserBusinessTie>> TiesAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, CancellationToken ct) =>
        (await connection.QueryAsync<UserBusinessTie>(new CommandDefinition("""
            SELECT business.id AS businessId, coalesce(business.created_by = @userId, false) AS isCreator,
                   business.verification_status = 'VERIFIED' AS isVerified,
                   latest.status AS claimStatus
            FROM provider.businesses business
            LEFT JOIN LATERAL (SELECT claim.status FROM provider.claims claim
                               WHERE claim.business_id = business.id AND claim.claimant_user_id = @userId
                               ORDER BY claim.created_at DESC, claim.id DESC LIMIT 1) latest ON true
            WHERE business.created_by = @userId
               OR business.id IN (SELECT business_id FROM provider.claims WHERE claimant_user_id = @userId)
            ORDER BY business.id
            """, new { userId }, transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<BusinessSummary>> SummariesAsync(DbConnection connection,
        DbTransaction? transaction, IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
        (await connection.QueryAsync<BusinessSummary>(new CommandDefinition("""
            SELECT id, display_name AS name, operational_status AS operationalStatus
            FROM provider.businesses WHERE id = ANY(@ids) ORDER BY display_name, id
            """, new { ids = businessIds.ToArray() }, transaction, cancellationToken: ct))).ToList();
}
