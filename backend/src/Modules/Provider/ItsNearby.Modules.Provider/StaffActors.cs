using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff member an audit row names (ARC-05.1, OPS-01.1), with the role they decide in: PLATFORM_ADMIN when they
/// hold it, else MODERATOR, as the endpoints' policy lets nobody else through. Read in the decision's transaction.
/// </summary>
public sealed class StaffActors(IStaffQueries staff, IAuditActors actors)
{
    public async Task<AuditActor> CurrentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid caller,
        CancellationToken ct)
    {
        var isAdmin = await staff.HoldsRoleAsync(connection, transaction, caller, [StaffAccess.PlatformAdmin], ct);
        return actors.CurrentUser(caller) with
        {
            Role = isAdmin ? StaffAccess.PlatformAdmin : StaffAccess.Moderator
        };
    }
}
