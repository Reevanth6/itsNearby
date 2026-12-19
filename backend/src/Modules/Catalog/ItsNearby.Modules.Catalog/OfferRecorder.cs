using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// What every provider write to an offer records besides the change, in its transaction (CS-47): the histories of
/// the facts it stated (design §4, §5, §7) and, when the offer is PUBLISHED before or after it, <c>OfferingChanged</c>
/// (EVT-15, §13.1) under the request's correlation id. No audit row: the business's own catalog edits aren't
/// privileged actions (owner Q15); the histories and <c>created_by</c>, <c>updated_by</c>, <c>removed_by</c> record
/// who did what (S-6).
/// </summary>
public sealed class OfferRecorder(OfferEventWriter events, IAuditActors actors)
{
    /// <summary>
    /// After an insert or an UPDATE of the offer: reads it as the write left it (the lock is already held), records
    /// its histories and its event, and returns it for the answer. <paramref name="before"/> is null for a create.
    /// </summary>
    public async Task<OfferRow> FinishAsync(OfferWrite write, OfferIds ids, OfferRow? before,
        Confirmations stated, CancellationToken ct)
    {
        var after = (await OfferRows.ReadAsync(write.Connection, write.Transaction, ids.OfferId, ids.BranchId, ct))!;
        await OfferWrites.RecordAsync(write, ids, after, stated, ct);
        if (IsPublished(before) || IsPublished(after))
            await events.WriteChangedAsync(write.Transaction, OfferEventSubject.Of(after),
                before is null ? [OfferChangedFields.Status] : OfferChanges.Between(before, after, stated),
                CauseOf(write));
        return after;
    }

    /// <summary>A removal: the offer is no longer readable as an offer, so its event is built from before.</summary>
    public Task RemovedAsync(OfferWrite write, OfferRow before, int version) =>
        IsPublished(before)
            ? events.WriteChangedAsync(write.Transaction,
                OfferEventSubject.Of(before) with { Status = OfferStatuses.Removed, Version = version },
                [OfferChangedFields.Status], CauseOf(write))
            : Task.CompletedTask;

    private EventCause CauseOf(OfferWrite write) => new(actors.CurrentCorrelationId(), write.Caller);

    private static bool IsPublished(OfferRow? offer) => offer?.Status == OfferStatuses.Published;
}
