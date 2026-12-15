using Dapper;
using ItsNearby.Modules.Identity.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>The claim a case is about, as far as "who is part of it" needs (design §2).</summary>
public sealed record CaseSides(Guid ClaimantId, Guid? ConflictGroupId, Guid BusinessId);

/// <summary>
/// OPS-01: staff who are part of a case (its claimant, another claimant in its conflict group, or anyone holding a
/// role on the business) may not take, open or see its evidence (design §2). One check for every path, so assign,
/// the case read and the evidence viewer can't disagree and strand a case with an assignee who can't open it.
/// </summary>
public static class CaseParticipants
{
    public static async Task<bool> IsPartOfCaseAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        IStaffQueries staff, (Guid Person, CaseSides Sides) check, CancellationToken ct)
    {
        var (person, sides) = check;
        if (person == sides.ClaimantId) return true;
        if (sides.ConflictGroupId is { } groupId && await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT EXISTS (SELECT 1 FROM provider.claims
                               WHERE conflict_group_id = @groupId AND claimant_user_id = @person)
                """, new { groupId, person }, transaction, cancellationToken: ct)))
            return true;
        return await staff.HoldsBusinessRoleAsync(connection, transaction, person, sides.BusinessId, ct);
    }
}
