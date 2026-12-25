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

    /// <summary>Whether each request asked for primary phones (ST-041).</summary>
    public List<bool> PhoneRequests { get; } = [];

    /// <summary>The primary phone each card has when phones are asked for.</summary>
    public string? PrimaryPhone { get; set; } = "+919876543210";

    public Task<IReadOnlyDictionary<Guid, BranchCard>> ReadAsync(BranchCardRequest request, CancellationToken ct)
    {
        Requests.Add(request.BranchIds);
        Moments.Add(request.Now);
        PhoneRequests.Add(request.IncludePrimaryPhones);
        IReadOnlyDictionary<Guid, BranchCard> cards = request.BranchIds.Where(id => !NotPublic.Contains(id))
            .ToDictionary(id => id, id => CardOf(id) with
            {
                PrimaryPhone = request.IncludePrimaryPhones ? PrimaryPhone : null,
                HasPhone = PrimaryPhone is not null
            });
        return Task.FromResult(cards);
    }

    public static BranchCard CardOf(Guid branchId, string managementStatus = "MANAGED") =>
        new(branchId, Name, "Koramangala", true, [new CardHours("09:00", "21:00")],
            new CardLiveStatus("AVAILABLE", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(2), false),
            managementStatus, "ACTIVE", "STOREFRONT", "sri-ganesh-electricals");
}
