using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// The Provider module's card details, for search's unit tests: every branch is public and open, with the name
/// <see cref="Name"/>, except those in <see cref="NotPublic"/>, which have none (ST-040 slice 2).
/// </summary>
internal sealed class TestBranchCards : IBranchCardSource
{
    public const string Name = "Test branch";

    public HashSet<Guid> NotPublic { get; } = [];

    public List<IReadOnlyCollection<Guid>> Requests { get; } = [];

    public List<DateTimeOffset> Moments { get; } = [];

    public Task<IReadOnlyDictionary<Guid, BranchCard>> ReadAsync(IReadOnlyCollection<Guid> branchIds, string locale,
        DateTimeOffset now, CancellationToken ct)
    {
        Requests.Add(branchIds);
        Moments.Add(now);
        IReadOnlyDictionary<Guid, BranchCard> cards = branchIds.Where(id => !NotPublic.Contains(id))
            .ToDictionary(id => id, id => CardOf(id));
        return Task.FromResult(cards);
    }

    public static BranchCard CardOf(Guid branchId, string managementStatus = "MANAGED") =>
        new(branchId, Name, "Koramangala", true, [new CardHours("09:00", "21:00")],
            new CardLiveStatus("AVAILABLE", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(2), false),
            managementStatus, "ACTIVE");
}
