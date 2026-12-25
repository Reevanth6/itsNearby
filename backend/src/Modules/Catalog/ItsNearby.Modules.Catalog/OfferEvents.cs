using System.Text.Json.Nodes;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Catalog;

/// <summary>An offer as its event names it: ids, the status after the write and the version it moved to.</summary>
public sealed record OfferEventSubject(Guid OfferId, Guid BranchId, Guid BusinessId, Guid CatalogItemId,
    string Status, int Version)
{
    public static OfferEventSubject Of(OfferRow row) =>
        new(row.Id, row.BranchId, row.BusinessId, row.Item.Id, row.Status, row.Version);
}

/// <summary>Who caused an event and under which request (03 §5's envelope): none for a job's own writes.</summary>
public sealed record EventCause(Guid CorrelationId, Guid? ActorUserId);

/// <summary>
/// <c>OfferingChanged</c> (EVT-15, ST-060 design §13.1), written in the write's transaction (ARC-04.1), so the event
/// exists exactly when the change does. Only an offer PUBLISHED before or after the write has anything to tell
/// Search; the callers decide that, and a change that names no field sends nothing.
/// </summary>
public sealed class OfferEventWriter(OutboxWriter outbox)
{
    private const string OfferAggregate = "Offer";

    /// <summary>In <paramref name="transaction"/>, on its connection.</summary>
    public Task WriteChangedAsync(NpgsqlTransaction transaction, OfferEventSubject offer,
        IReadOnlyList<string> changedFields, EventCause cause) =>
        changedFields.Count == 0
            ? Task.CompletedTask
            : outbox.WriteAsync(transaction.Connection!, transaction, CatalogEvents.OfferingChanged, OfferAggregate,
                offer.OfferId,
                new OfferingChangedPayload(offer.OfferId, offer.BranchId, offer.BusinessId, offer.CatalogItemId,
                    offer.Status, changedFields, offer.Version),
                cause.CorrelationId, cause.ActorUserId);
}

/// <summary>
/// The public fields a write changed (design §13.1): read from the offer before and after it, so the item it now points
/// at counts, and from which facts it stated, since a confirmation changes a fact's freshness without changing its
/// value. Never a value, a SKU or a quantity: a change of only those names nothing.
/// </summary>
public static class OfferChanges
{
    public static IReadOnlyList<string> Between(OfferRow before, OfferRow after, Confirmations stated)
    {
        var changed = new List<string>();
        if (before.Status != after.Status) changed.Add(OfferChangedFields.Status);
        if (TitleOf(before) != TitleOf(after)) changed.Add(OfferChangedFields.Title);
        if (before.Item.CategoryId != after.Item.CategoryId) changed.Add(OfferChangedFields.Category);
        if (stated.PriceChange is not null) changed.Add(OfferChangedFields.Price);
        if (stated.StatesStock) changed.Add(OfferChangedFields.Stock);
        if (stated.StatesServiceDetails) changed.Add(OfferChangedFields.ServiceDetails);
        if (stated.StatesAvailability) changed.Add(OfferChangedFields.Availability);
        if (before.ValidUntil != after.ValidUntil) changed.Add(OfferChangedFields.Validity);
        if (before.Description != after.Description || before.DescriptionKn != after.DescriptionKn)
            changed.Add(OfferChangedFields.Description);
        if (!SameJson(before.Attributes, after.Attributes) || !SameJson(before.Item.Attributes, after.Item.Attributes))
            changed.Add(OfferChangedFields.Attributes);
        if (!SameJson(before.Batches, after.Batches)) changed.Add(OfferChangedFields.Batches);
        return changed;
    }

    /// <summary>What a card shows as the offer's name: the title, its Kannada, the brand and the model.</summary>
    private static (string, string?, string?, string?) TitleOf(OfferRow row) =>
        (row.TitleOverride ?? row.Item.CanonicalName, row.TitleOverrideKn ?? row.Item.CanonicalNameKn, row.Item.Brand,
            row.Item.Model);

    /// <summary>Postgres prints jsonb its own way, so two texts are compared as JSON, not as text.</summary>
    private static bool SameJson(string before, string after) =>
        JsonNode.DeepEquals(JsonNode.Parse(before), JsonNode.Parse(after));
}
