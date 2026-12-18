using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-060 design §7 (01 §5.4, CAT-06, 07 SD-6, owner Q1 and Q2): the one freshness rule.</summary>
public sealed class OfferFreshnessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromHours(72);

    private static OfferFreshnessState StateAt(TimeSpan age, bool isManaged = true) =>
        OfferFreshness.StateOf(new FreshnessFact(Now - age, Window, isManaged), Now);

    [Fact]
    public void A_fact_is_fresh_to_its_window_aging_to_twice_it_then_stale()
    {
        Assert.Equal(OfferFreshnessState.Fresh, StateAt(TimeSpan.Zero));
        Assert.Equal(OfferFreshnessState.Fresh, StateAt(Window));
        Assert.Equal(OfferFreshnessState.Aging, StateAt(Window + TimeSpan.FromTicks(1)));
        Assert.Equal(OfferFreshnessState.Aging, StateAt(Window * 2));
        Assert.Equal(OfferFreshnessState.Stale, StateAt(Window * 2 + TimeSpan.FromTicks(1)));
    }

    [Fact]
    public void Never_confirmed_is_unknown_to_the_provider_and_stale_to_the_public()
    {
        var never = new FreshnessFact(null, Window, true);

        Assert.Equal(OfferFreshnessState.Unknown, OfferFreshness.StateOf(never, Now));
        Assert.Equal(OfferFreshnessState.Stale, OfferFreshness.PublicStateOf(never, Now));
    }

    [Fact]
    public void An_unmanaged_business_is_stale_however_recent()
    {
        Assert.Equal(OfferFreshnessState.Stale, StateAt(TimeSpan.Zero, isManaged: false));
        Assert.Equal(OfferFreshnessState.Stale,
            OfferFreshness.StateOf(new FreshnessFact(null, Window, false), Now));
    }

    [Fact]
    public void A_confirmation_before_the_current_management_counts_as_none()
    {
        // S-9: after a reclaim, the old owner's confirmations no longer count.
        var confirmed = Now.AddHours(-1);

        Assert.Equal(OfferFreshnessState.Unknown, OfferFreshness.StateOf(
            new FreshnessFact(confirmed, Window, true, ManagedSince: Now.AddMinutes(-30)), Now));
        Assert.Equal(OfferFreshnessState.Fresh, OfferFreshness.StateOf(
            new FreshnessFact(confirmed, Window, true, ManagedSince: confirmed), Now));
    }

    [Fact]
    public void Past_its_end_every_fact_of_an_offer_is_expired()
    {
        var fact = new FreshnessFact(Now, Window, true, ValidUntil: Now);

        Assert.Equal(OfferFreshnessState.Expired, OfferFreshness.StateOf(fact, Now));
        Assert.Equal(OfferFreshnessState.Fresh,
            OfferFreshness.StateOf(fact with { ValidUntil = Now.AddTicks(1) }, Now));
        Assert.Equal(OfferFreshnessState.Stale, OfferFreshness.PublicStateOf(fact, Now));
    }

    [Fact]
    public void Each_state_has_its_label_and_the_public_sees_three()
    {
        Assert.Equal(["FRESH", "AGING", "STALE", "UNKNOWN", "EXPIRED"],
            Enum.GetValues<OfferFreshnessState>().Select(OfferFreshness.LabelOf));
        Assert.Equal(OfferFreshnessState.Aging, OfferFreshness.PublicStateOf(
            new FreshnessFact(Now - Window * 2, Window, true), Now));
        Assert.Equal(OfferFreshnessState.Fresh,
            OfferFreshness.PublicStateOf(new FreshnessFact(Now, Window, true), Now));
    }
}
