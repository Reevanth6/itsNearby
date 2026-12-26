using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Trust;

/// <summary>A connection and its transaction, passed together.</summary>
internal sealed record ReportScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction)
{
    public Task<int> ExecuteAsync(string sql, object parameters, CancellationToken ct) =>
        Connection.ExecuteAsync(new CommandDefinition(sql, parameters, Transaction, cancellationToken: ct));

    public Task<T?> ReadAsync<T>(string sql, object parameters, CancellationToken ct) =>
        Connection.QuerySingleOrDefaultAsync<T>(new CommandDefinition(sql, parameters, Transaction,
            cancellationToken: ct));

    /// <summary>One at a time for this key, until the transaction ends (CS-46).</summary>
    public Task LockAsync(string key, CancellationToken ct) =>
        ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key }, ct);
}

/// <summary>What reports are about: a public shop, and an item of it (ARC-02.3: read from the public views).</summary>
internal sealed record ReportTarget(Guid BusinessId, string ManagementStatus, string OperationalStatus,
    string? OfferTitle)
{
    /// <summary>Someone manages it, and its owner can still change it: a shop closed for good is read-only.</summary>
    public bool CanShopAnswer => ManagementStatus == "MANAGED" && OperationalStatus != "PERMANENTLY_CLOSED";
}

internal static class ReportTargets
{
    /// <summary>Null when the shop isn't public, or the item isn't, or isn't this shop's.</summary>
    public static async Task<ReportTarget?> FindAsync(NpgsqlConnection connection, Guid branchId, Guid? offerId,
        CancellationToken ct)
    {
        var target = await connection.QuerySingleOrDefaultAsync<ReportTarget>(new CommandDefinition("""
            SELECT branch.business_id AS businessId, branch.management_status AS managementStatus,
                   branch.operational_status AS operationalStatus, offer.title AS offerTitle
            FROM provider.v_public_branches branch
            LEFT JOIN catalog.v_public_offers offer
                   ON offer.offer_id = @offerId AND offer.branch_id = branch.branch_id
            WHERE branch.branch_id = @branchId
            """, new { branchId, offerId }, cancellationToken: ct));
        return offerId is not null && target?.OfferTitle is null ? null : target;
    }
}
