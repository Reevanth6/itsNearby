using System.Globalization;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A service-area provider's own address, sealed (security review ST-051 S-3; DB-00.9, DB-02.1): AES-GCM with the
/// associated data naming the branch and the column, so a ciphertext copied to another branch or column fails. Only
/// this class reads <c>provider.branch_private_addresses</c>; no view joins it, and no event, log or search document
/// carries what it holds.
/// </summary>
public sealed class PrivateAddresses(FieldEncryptor encryptor, IIdGenerator ids)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Writes the branch's private address, replacing any it had, in the caller's transaction.</summary>
    public Task SaveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid branchId,
        PrivateAddressDto address, CancellationToken ct)
    {
        var sealedAddress = encryptor.Encrypt(JsonSerializer.Serialize(new SealedAddress(address.Line1, address.Line2,
            address.Landmark, address.Pincode), Json), AddressAssociatedData(branchId));
        var sealedPoint = address is { Lat: { } lat, Lon: { } lon }
            ? encryptor.Encrypt(string.Create(CultureInfo.InvariantCulture, $"{lat},{lon}"),
                PointAssociatedData(branchId))
            : null;
        return connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.branch_private_addresses (id, branch_id, address_ciphertext, point_ciphertext,
              key_version)
            VALUES (@id, @branchId, @address, @point, @keyVersion)
            ON CONFLICT (branch_id) DO UPDATE
              SET address_ciphertext = excluded.address_ciphertext, point_ciphertext = excluded.point_ciphertext,
                  key_version = excluded.key_version
            """, new
        {
            id = ids.NewId(),
            branchId,
            address = sealedAddress.Ciphertext,
            point = sealedPoint?.Ciphertext,
            keyVersion = sealedAddress.KeyVersion
        }, transaction, cancellationToken: ct));
    }

    /// <summary>
    /// Security review ST-051 S-3: an archived branch keeps no private address. Deleted in the archive's transaction;
    /// a branch with none (a storefront) deletes nothing.
    /// </summary>
    public static Task DeleteAsync(BranchWrite write, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.branch_private_addresses WHERE branch_id = @branchId",
            new { branchId = write.BranchId }, write.Transaction, cancellationToken: ct));

    /// <summary>The branch's private address, opened, or null when it has none.</summary>
    public async Task<PrivateAddressDto?> ReadAsync(NpgsqlConnection connection, Guid branchId,
        CancellationToken ct) => (await ReadAsync(connection, null, [branchId], ct)).GetValueOrDefault(branchId);

    /// <summary>The private addresses of those of the branches that have one, opened, in one query.</summary>
    public async Task<IReadOnlyDictionary<Guid, PrivateAddressDto>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, IReadOnlyCollection<Guid> branchIds, CancellationToken ct) =>
        (await connection.QueryAsync<SealedRow>(new CommandDefinition("""
            SELECT branch_id AS branchId, address_ciphertext AS address, point_ciphertext AS point,
                   key_version AS keyVersion
            FROM provider.branch_private_addresses WHERE branch_id = ANY(@branchIds)
            """, new { branchIds = branchIds.ToArray() }, transaction, cancellationToken: ct)))
        .ToDictionary(row => row.BranchId, Open);

    private PrivateAddressDto Open(SealedRow row)
    {
        var branchId = row.BranchId;
        var address = JsonSerializer.Deserialize<SealedAddress>(
            encryptor.Decrypt(new EncryptedValue(row.Address, row.KeyVersion), AddressAssociatedData(branchId)), Json)!;
        var point = row.Point is null
            ? null
            : encryptor.Decrypt(new EncryptedValue(row.Point, row.KeyVersion), PointAssociatedData(branchId))
                .Split(',').Select(part => double.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        return new PrivateAddressDto(address.Line1, address.Line2, address.Landmark, address.Pincode, point?[0],
            point?[1]);
    }

    private static string AddressAssociatedData(Guid branchId) =>
        $"provider.branch_private_addresses.address_ciphertext:{branchId}";

    private static string PointAssociatedData(Guid branchId) =>
        $"provider.branch_private_addresses.point_ciphertext:{branchId}";

    private sealed record SealedAddress(string Line1, string? Line2, string? Landmark, string Pincode);

    private sealed record SealedRow(Guid BranchId, byte[] Address, byte[]? Point, short KeyVersion);
}
