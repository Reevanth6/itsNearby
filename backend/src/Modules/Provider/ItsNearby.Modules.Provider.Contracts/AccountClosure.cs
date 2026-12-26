using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>What happens to a business when an owner closes their account (ST-115 design §2; BUG-032).</summary>
public static class ClosureOutcomes
{
    /// <summary>It stays listed as not managed by its owner, without their data, and can be claimed.</summary>
    public const string StaysUnmanaged = "STAYS_UNMANAGED";

    /// <summary>Another owner keeps it, and nothing of it changes.</summary>
    public const string StaysWithCoOwner = "STAYS_WITH_CO_OWNER";

    /// <summary>It stays suspended, so nobody sees it.</summary>
    public const string StaysSuspended = "STAYS_SUSPENDED";

    /// <summary>It was never published, so it is archived.</summary>
    public const string Removed = "REMOVED";
}

/// <summary>
/// One business of a person who may close their account, and its outcome (<see cref="ClosureOutcomes"/>).
/// <see cref="HasPublicPlace"/> is false for one run from home: its name and area stay public (DEC-089 item 3).
/// </summary>
public sealed record ClosingBusiness(Guid Id, string Name, string Outcome, bool HasPublicPlace);

/// <summary>
/// Provider's answer for Identity's "delete my account" page (V2-LIF-01.2, ARC-02.1): what the deletion would do to
/// each of the person's businesses, by the rule the deletion itself follows. A co-owner may leave before it runs, so
/// the page reads it again just before it asks.
/// </summary>
public interface IAccountClosurePreview
{
    Task<IReadOnlyList<ClosingBusiness>> BusinessesOfAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, CancellationToken ct);
}
