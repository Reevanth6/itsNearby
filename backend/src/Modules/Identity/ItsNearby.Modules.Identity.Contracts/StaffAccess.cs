namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>
/// Platform staff roles (01 §1.4) held in <c>identity.role_assignments</c>, and the policy an admin endpoint in any
/// module requires for 03 §4.15 "M/A": an active MODERATOR or PLATFORM_ADMIN assignment, a live session and the
/// required consents (DEC-006, DEC-020). Use it as <c>RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin)</c>.
/// </summary>
public static class StaffAccess
{
    public const string Moderator = "MODERATOR";
    public const string PlatformAdmin = "PLATFORM_ADMIN";

    /// <summary>The authorization policy name for moderator-or-admin endpoints.</summary>
    public const string ModeratorOrPlatformAdmin = "staff-moderator-or-platform-admin";

    /// <summary>
    /// The same, for a PLATFORM_ADMIN alone (03 §4.15 "A"): a person's account, suspensions and locks (ST-081).
    /// </summary>
    public const string PlatformAdminOnly = "staff-platform-admin-only";
}
