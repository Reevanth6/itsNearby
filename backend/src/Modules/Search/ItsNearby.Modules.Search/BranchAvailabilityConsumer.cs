using Dapper;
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
/// ST-053 slice a2 (design §14, architect F1): a live status set or cleared (EVT-11) rewrites the branch's row, and a
/// business's operational status (EVT-13) rewrites its public branches' rows; the request writes none of them.
/// </summary>
public sealed class BranchAvailabilityConsumer(BranchAvailabilityWriter writer, IClock clock) : IEventConsumer
{
    public const string Name = "search-availability";

    public string ConsumerName => Name;

    // At most ShopLocation:MaxBranchesPerBusiness rows, as the indexer's fan-out (design §14).
    private const string BusinessBranchesSql = """
        SELECT branch_id FROM provider.v_public_branches WHERE business_id = @businessId ORDER BY branch_id
        """;

    public IReadOnlySet<string> EventTypes { get; } = new HashSet<string>
    {
        ProviderEvents.BranchUpdated, ProviderEvents.LiveStatusChanged, ProviderEvents.BusinessOperationalStatusChanged,
        ProviderEvents.BusinessManagementChanged
    };

    public string Queue => SearchIndexer.QueueName;

    /// <summary>
    /// A <c>BranchUpdated</c>'s and a <c>LiveStatusChanged</c>'s aggregate is the branch; a
    /// <c>BusinessOperationalStatusChanged</c>'s and a <c>BusinessManagementChanged</c>'s, the business.
    /// </summary>
    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct) =>
        await writer.WriteAsync(await BranchesOfAsync(delivery, ct), clock.UtcNow, delivery.Transaction, ct);

    private static async Task<IReadOnlyCollection<Guid>> BranchesOfAsync(EventDelivery delivery, CancellationToken ct)
    {
        var changeEvent = delivery.Event;
        if (changeEvent.Type is ProviderEvents.BranchUpdated or ProviderEvents.LiveStatusChanged)
            return [changeEvent.AggregateId];
        var branchIds = await delivery.Connection.QueryAsync<Guid>(new CommandDefinition(BusinessBranchesSql,
            new { businessId = changeEvent.AggregateId }, delivery.Transaction, cancellationToken: ct));
        return branchIds.AsList();
    }
}
