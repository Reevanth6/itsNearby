using System.Collections.Concurrent;
using ItsNearby.Contracts;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// A test-only search document source (DEC-018): facts kept in memory, where ST-051's and ST-060's sources will read
/// them from their modules' public views.
/// </summary>
public sealed class TestDocumentSource(string docKind, params string[] eventTypes) : ISearchDocumentSource
{
    private readonly ConcurrentDictionary<Guid, SearchDocumentFacts> _facts = new();
    private Func<Task>? _afterNextLoad;
    private int _changedByCalls;

    public string DocKind => docKind;

    public IReadOnlySet<string> EventTypes { get; } = eventTypes.ToHashSet();

    /// <summary>The documents an event changes; by default the event's aggregate, of this kind.</summary>
    public Func<IntegrationEvent, IReadOnlyCollection<SearchDocumentKey>> ChangedBy { get; set; } =
        changeEvent => [new(docKind, changeEvent.AggregateId)];

    public int ChangedByCalls => _changedByCalls;

    /// <summary>A document every load also returns, though nobody asked for it.</summary>
    public SearchDocumentFacts? Stray { get; set; }

    public void Put(SearchDocumentFacts facts) => _facts[facts.Id] = facts;

    public void Remove(Guid id) => _facts.TryRemove(id, out _);

    /// <summary>The next load runs this after reading, before returning: a race test's gate.</summary>
    public void HoldNextLoad(Func<Task> afterLoad) => _afterNextLoad = afterLoad;

    public Task<IReadOnlyCollection<SearchDocumentKey>> DocumentsChangedByAsync(IntegrationEvent changeEvent,
        IndexingTransaction transaction, CancellationToken ct)
    {
        Interlocked.Increment(ref _changedByCalls);
        return Task.FromResult(ChangedBy(changeEvent));
    }

    public async Task<IReadOnlyList<SearchDocumentFacts>> LoadAsync(IReadOnlyCollection<Guid> documentIds,
        IndexingTransaction transaction, CancellationToken ct)
    {
        List<SearchDocumentFacts> loaded =
            [.. documentIds.Select(id => _facts.GetValueOrDefault(id)).OfType<SearchDocumentFacts>()];
        if (Stray is not null) loaded.Add(Stray);
        var afterLoad = Interlocked.Exchange(ref _afterNextLoad, null);
        if (afterLoad is not null) await afterLoad();
        return loaded;
    }

    public Task<IReadOnlyList<Guid>> ListIdsAsync(Guid afterId, int limit, IndexingTransaction transaction,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>(_facts.Keys.Where(id => UuidOrder.Instance.Compare(id, afterId) > 0)
            .Order(UuidOrder.Instance).Take(limit).ToList());
}
