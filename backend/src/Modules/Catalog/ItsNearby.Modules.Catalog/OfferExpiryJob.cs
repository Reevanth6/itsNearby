using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// SM-05's one stored move the clock makes (ST-060 design §8, A-8, A-11): PUBLISHED offers whose <c>valid_until</c>
/// has passed become EXPIRED, dated (<c>expired_at</c>, which a later publish compares the price's confirmation
/// against), each with <c>OfferingChanged</c>, in one transaction per batch. Public answers don't wait for it:
/// <c>v_public_offers</c> filters on <c>valid_until</c> when read, by the database's clock, so an offer past its end
/// is hidden there up to one interval (plus any skew from the worker's clock) before its row and event say EXPIRED.
/// Search's offer documents (slice 3) must filter on <c>valid_until</c> too, not wait for this event.
/// <para>
/// Locks (§14): offer rows only, <c>FOR NO KEY UPDATE SKIP LOCKED</c>, in <c>ix_offers_expiry</c>'s order, so it never
/// waits and can't be part of a lock cycle; an offer an edit holds is taken by a later run. A full batch queues the
/// next at once, with no dedup key, so a backlog doesn't wait for the next window.
/// </para>
/// </summary>
public sealed class OfferExpiryJob(CatalogJobOptions options, OfferEventWriter events, JobScheduler jobs,
    IClock clock) : IJobHandler
{
    public const string JobTypeName = "catalog.expire-offers";

    public string JobType => JobTypeName;

    /// <summary>ARC-04.8: every <c>Catalog:Expiry:IntervalMinutes</c>, so the worker's start checks it.</summary>
    public static RecurringJob ScheduleOf(CatalogJobOptions options) =>
        new(JobTypeName, TimeSpan.FromMinutes(options.ExpiryIntervalMinutes));

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var expired = (await job.Connection.QueryAsync<ExpiredOffer>(new CommandDefinition($"""
            UPDATE catalog.offers offer
            SET status = '{OfferStatuses.Expired}', expired_at = @now
            FROM (SELECT id FROM catalog.offers
                  WHERE status = '{OfferStatuses.Published}' AND valid_until <= @now
                  ORDER BY valid_until, id
                  LIMIT @batchSize
                  FOR NO KEY UPDATE SKIP LOCKED) due
            WHERE offer.id = due.id
            RETURNING offer.id AS offerId, offer.branch_id AS branchId, offer.business_id AS businessId,
                      offer.catalog_item_id AS catalogItemId, offer.version
            """, new { now = clock.UtcNow, batchSize = options.ExpiryBatchSize }, job.Transaction,
            cancellationToken: ct))).OrderBy(offer => offer.OfferId).ToList();
        // A scheduled run has no request: the job is the cause, and nobody acted.
        var cause = new EventCause(job.CorrelationId.GetValueOrDefault(job.Id), null);
        foreach (var offer in expired)
            await events.WriteChangedAsync(job.Transaction,
                new OfferEventSubject(offer.OfferId, offer.BranchId, offer.BusinessId, offer.CatalogItemId,
                    OfferStatuses.Expired, offer.Version), [OfferChangedFields.Status], cause);
        if (expired.Count == options.ExpiryBatchSize)
            await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(JobTypeName, new { }), ct);
    }

    private sealed record ExpiredOffer(Guid OfferId, Guid BranchId, Guid BusinessId, Guid CatalogItemId,
        int Version);
}
