namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// The <c>businesses.management_status</c> values more than one module tells apart (03 §3.2, D036, D037), as
/// <see cref="BusinessManagementChangedPayload"/> and the public views carry them.
/// </summary>
public static class ManagementStatuses
{
    public const string Managed = "MANAGED";
    public const string Unmanaged = "UNMANAGED";
}
