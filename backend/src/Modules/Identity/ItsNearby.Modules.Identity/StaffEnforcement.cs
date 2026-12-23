using System.Data.Common;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>Identity's answer to <see cref="IStaffEnforcement"/>: the live role, then the grant.</summary>
public sealed class StaffEnforcement(IStaffQueries staff, IStepUpGrants stepUps) : IStaffEnforcement
{
    public async Task<Error?> RefusalAsync(DbConnection connection, DbTransaction transaction, EnforcingAdmin admin,
        CancellationToken ct)
    {
        if (!await staff.HoldsRoleAsync(connection, transaction, admin.UserId, [StaffAccess.PlatformAdmin], ct))
            return StaffEnforcementErrors.NotAdmin;
        return await stepUps.TryConsumeAsync(admin.SessionId, StepUpPurposes.StaffEnforcement, admin.StepUpToken,
            transaction, ct)
            ? null
            : StaffEnforcementErrors.StepUpRequired;
    }
}
