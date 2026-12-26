using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.Modules.Identity;

/// <summary>Identity's answer to <see cref="IStaffQueries"/>, from its own tables.</summary>
public sealed class StaffQueries : IStaffQueries
{
    // A deleted account keeps a marker in place of its phone (DB-01.4), which has no digits to show.
    private const string FormerUserPhone = "former user";

    public Task<bool> HoldsRoleAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        IReadOnlyCollection<string> roles, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE user_id = @userId AND status = @active AND role = ANY(@roles)
                             AND business_id IS NULL)
            """, new { userId, active = RoleAssignmentStatus.Active, roles = roles.ToArray() }, transaction,
            cancellationToken: ct));

    public Task<bool> HoldsBusinessRoleAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE user_id = @userId AND business_id = @businessId AND status = @active)
            """, new { userId, businessId, active = RoleAssignmentStatus.Active }, transaction,
            cancellationToken: ct));

    public Task<bool> HasHeldBusinessRoleAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE user_id = @userId AND business_id = @businessId)
            """, new { userId, businessId }, transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<Guid>> BusinessesEverHeldAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT business_id FROM identity.role_assignments
            WHERE user_id = @userId AND business_id IS NOT NULL
            """, new { userId }, transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<StaffUserSummary>> SummariesAsync(DbConnection connection,
        DbTransaction? transaction, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<(Guid Id, string Phone, string Status, DateTime CreatedAt)>(
            new CommandDefinition("""
                SELECT id, phone_e164, status, created_at FROM identity.users WHERE id = ANY(@ids)
                """, new { ids = userIds.ToArray() }, transaction, cancellationToken: ct));
        return rows.Select(row => new StaffUserSummary(row.Id, MaskOf(row.Phone, row.Status), row.Status,
            new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)))).ToList();
    }

    /// <summary>The masked phone, or <c>former user</c> for a closed account or its marker (DB-01.4).</summary>
    public static string MaskOf(string phone, string status) =>
        status is "ANONYMISED" or "CLOSED" || !phone.StartsWith('+') || phone.Length < 8
            ? FormerUserPhone
            : PhoneNumbers.Mask(phone);
}
