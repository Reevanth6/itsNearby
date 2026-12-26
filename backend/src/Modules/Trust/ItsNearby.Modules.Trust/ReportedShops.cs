using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Trust;

/// <summary>What customers see of a reported shop now, from the public view only (ARC-02.3, LOC-05).</summary>
internal static class ReportedShops
{
    /// <summary>The phone a customer would call: the primary one, else the first.</summary>
    public const string PhoneOf = """
        (SELECT contact ->> 'value' FROM jsonb_array_elements(branch.public_contacts) contact
         WHERE contact ->> 'kind' = 'PHONE' ORDER BY (contact ->> 'isPrimary')::boolean DESC LIMIT 1)
        """;

    public static Task<ReportedShopNow?> NowAsync(NpgsqlConnection connection, Guid branchId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ReportedShopNow>(new CommandDefinition($"""
            SELECT branch.name AS name, branch.location_type AS locationType, locality.name_en AS localityName,
                   branch.public_address_text AS address, {PhoneOf} AS phone,
                   branch.operational_status AS operationalStatus
            FROM provider.v_public_branches branch
            LEFT JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
            WHERE branch.branch_id = @branchId
            """, new { branchId }, cancellationToken: ct));

    /// <summary>The localities of those branches that are public and have one.</summary>
    public static async Task<Dictionary<Guid, string>> LocalitiesAsync(NpgsqlConnection connection,
        IEnumerable<Guid> branchIds, CancellationToken ct) =>
        (await connection.QueryAsync<(Guid BranchId, string Locality)>(new CommandDefinition("""
            SELECT branch.branch_id, locality.name_en
            FROM provider.v_public_branches branch
            JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
            WHERE branch.branch_id = ANY(@branchIds)
            """, new { branchIds = branchIds.Distinct().ToArray() }, cancellationToken: ct)))
        .ToDictionary(branch => branch.BranchId, branch => branch.Locality);
}
