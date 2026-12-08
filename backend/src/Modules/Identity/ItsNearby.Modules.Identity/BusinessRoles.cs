using System.Collections.Frozen;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// The business roles of 01 §1.4, granted with provider claims (ST-050). Only these give provider access (ARC-07.7);
/// the platform staff roles (<c>StaffAccess</c>) don't. Internal until the provider policies (ST-050) need them.
/// </summary>
internal static class BusinessRoles
{
    public const string Owner = "OWNER";
    public const string BranchManager = "BRANCH_MANAGER";
    public const string CatalogEditor = "CATALOG_EDITOR";

    public static readonly FrozenSet<string> All =
        new[] { Owner, BranchManager, CatalogEditor }.ToFrozenSet(StringComparer.Ordinal);
}
