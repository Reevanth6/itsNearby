using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// What a branch write records besides the change (ARC-04, ARC-05): the audit row, who and which request, and the
/// <c>BranchUpdated</c> event.
/// </summary>
public sealed record BranchRecorders(IAuditLog Audit, IAuditActors Actors, BranchEventWriter Events);

/// <summary>
/// A change to send as <c>BranchUpdated</c>: the business, what changed, the status after, the new version.
/// </summary>
public sealed record BranchChange(Guid BusinessId, IReadOnlyList<string> ChangedFields, string Status, int Version);

/// <summary>
/// <c>BranchUpdated</c> (EVT-09, ST-051 design §16.2), written in the write's transaction (ARC-04.1), so the event
/// exists exactly when the change does. Only a branch that is public before or after the write has anything to tell
/// Search or the web; the callers decide that, and a change that names no field sends nothing.
/// </summary>
public sealed class BranchEventWriter(OutboxWriter outbox, IAuditActors actors)
{
    private const string BranchAggregate = "Branch";

    public Task WriteUpdatedAsync(BranchWrite write, BranchChange change, CancellationToken ct) =>
        change.ChangedFields.Count == 0
            ? Task.CompletedTask
            : outbox.WriteAsync(write.Connection, write.Transaction, ProviderEvents.BranchUpdated, BranchAggregate,
                write.BranchId,
                new BranchUpdatedPayload(write.BranchId, change.BusinessId, change.ChangedFields, change.Status,
                    change.Version),
                actors.CurrentCorrelationId(), actorUserId: write.Caller);

    /// <summary>
    /// Another branch event (ST-051 slice 5: <c>BranchLocationFlagged</c>, <c>BranchLocationReviewDecided</c>,
    /// <c>BranchPhonesChanged</c>), in the write's transaction (ARC-04.1). Its payload holds ids, counts and codes
    /// only.
    /// </summary>
    public Task WriteAsync(BranchWrite write, string type, object payload, CancellationToken ct) =>
        outbox.WriteAsync(write.Connection, write.Transaction, type, BranchAggregate, write.BranchId, payload,
            actors.CurrentCorrelationId(), actorUserId: write.Caller);

    /// <summary>
    /// <c>BranchUpdated[business]</c> for each PUBLISHED branch of the business (ST-053 design §17.2, architect §18 q1,
    /// F4), at each branch's own version, in the caller's transaction. The caller holds the business row locked, so a
    /// publish or unpublish waits for it and the list is the one that commits. One row an event, written in a loop:
    /// <see cref="OutboxWriter"/> writes one event a call, and a business has at most
    /// <c>ShopLocation:MaxBranchesPerBusiness</c> branches (5), so the transaction stays short.
    /// </summary>
    public async Task WritePublishedBranchesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid businessId, Guid caller, CancellationToken ct)
    {
        var published = await connection.QueryAsync<PublishedBranch>(new CommandDefinition("""
            SELECT id, version FROM provider.branches
            WHERE business_id = @businessId AND status = @published
            ORDER BY id
            """, new { businessId, published = BranchStatuses.Published }, transaction, cancellationToken: ct));
        foreach (var branch in published)
            await WriteUpdatedAsync(new BranchWrite(connection, transaction, branch.Id, caller),
                new BranchChange(businessId, [BranchChangedFields.Business], BranchStatuses.Published,
                    branch.Version), ct);
    }

    private sealed record PublishedBranch(Guid Id, int Version);

    /// <summary>
    /// The public fields a patch changed (LOC-05: never the private address). A location left pending for staff
    /// changes nothing public, so it isn't named; the radius that followed a moved anchor is.
    /// </summary>
    public static IReadOnlyList<string> ChangedByPatch(BranchRow before, BranchRow after, bool areasFollowed)
    {
        var changed = new List<string>();
        if (before.Name != after.Name) changed.Add(BranchChangedFields.Name);
        if (before.NameKn != after.NameKn) changed.Add(BranchChangedFields.NameKn);
        if (before.PublicLat != after.PublicLat || before.PublicLon != after.PublicLon
            || before.PublicAddressText != after.PublicAddressText)
            changed.Add(BranchChangedFields.Location);
        if (!Nullable.Equals(before.LocalityId, after.LocalityId) || before.Pincode != after.Pincode)
            changed.Add(BranchChangedFields.Locality);
        if (areasFollowed) changed.Add(BranchChangedFields.ServiceAreas);
        return changed;
    }
}
