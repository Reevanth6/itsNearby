namespace ItsNearby.Modules.Trust.Contracts;

/// <summary>
/// What several people say may be a fraud, while staff still have time to decide (DEC-104 item 2). For the search's
/// ranking only: nobody outside is told, so it is part of no answer.
/// </summary>
public interface ISeriousReports
{
    /// <summary>What is under such a report at that time: a shop by its branch's id, an item by its offer's.</summary>
    Task<IReadOnlySet<Guid>> SubjectsAsync(DateTimeOffset at, CancellationToken ct);
}
