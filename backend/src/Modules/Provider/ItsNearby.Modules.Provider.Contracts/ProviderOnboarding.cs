using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// ARC-07.7.1 (DEC-059 item 3, ST-054 design §9.1): whether a user is on their way to running a business without
/// holding a role yet, so the apps open provider mode for them: they created an open draft nobody owns, or hold an
/// open claim (SUBMITTED, IN_REVIEW, INFO_REQUESTED, or REJECTED and still appealable). Identity puts the answer in
/// MeDto as one boolean, and reveals nothing else of it (security review ST-054).
/// </summary>
public interface IProviderOnboarding
{
    Task<bool> IsOnboardingAsync(DbConnection connection, Guid userId, CancellationToken ct);
}
