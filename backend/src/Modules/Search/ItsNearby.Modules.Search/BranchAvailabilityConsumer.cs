using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// ST-051 design §17.4: a branch's <c>search.branch_availability</c> row is rewritten when the branch changes
/// (<c>BranchUpdated</c>, EVT-09), so a branch just published passes the <c>openNow</c> and <c>liveStatus</c> filters
/// at once, not after the daily refresh; a branch no longer public loses its row and its documents' copies. It runs in
/// its own delivery with the writer's lock order (the row, patterns, then documents). The indexer takes index state,
/// then the row, then documents, and never holds a document while it waits for the row, so neither waits on the
/// other in a cycle; in either order the document ends with the row's values (CS-45, architect review §20).
/// </summary>
public sealed class BranchAvailabilityConsumer(BranchAvailabilityWriter writer, IClock clock) : IEventConsumer
{
    public const string Name = "search-availability";

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } = new HashSet<string> { ProviderEvents.BranchUpdated };

    public string Queue => SearchIndexer.QueueName;

    /// <summary>A <c>BranchUpdated</c>'s aggregate is the branch.</summary>
    public Task HandleAsync(EventDelivery delivery, CancellationToken ct) =>
        writer.WriteAsync([delivery.Event.AggregateId], clock.UtcNow, delivery.Transaction, ct);
}
