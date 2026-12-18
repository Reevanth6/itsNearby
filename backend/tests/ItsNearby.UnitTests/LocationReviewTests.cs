using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 1: which locations staff check first (01 §4.4; design §13; security review ST-051 S-1, S-2).
/// </summary>
public sealed class LocationReviewTests
{
    private static readonly ShopLocationOptions Options = new();

    /// <summary>A GPS point at its address, in its locality, never moved.</summary>
    private static readonly LocationFacts AtTheShop = new(IsInRegion: true, MetresFromAddress: 20,
        IsInLocality: true, MetresMoved: null, RecentChanges: 0);

    private static string? ReasonOf(LocationFacts facts, string source = LocationSources.OwnerGps,
        bool isDraft = true) => LocationChecks.ReviewReasonOf(facts, source, isDraft, Options);

    [Fact]
    public void A_gps_point_at_its_address_needs_no_check()
    {
        Assert.Null(ReasonOf(AtTheShop));
        Assert.Null(ReasonOf(AtTheShop with { MetresFromAddress = 300 }));
    }

    [Fact]
    public void A_gps_point_far_from_its_address_waits_for_staff()
    {
        // Security review ST-051 S-2: someone standing elsewhere can't move a shop by GPS alone.
        Assert.Equal(LocationReviewReasons.GpsFarFromAddress, ReasonOf(AtTheShop with { MetresFromAddress = 301 }));
    }

    [Fact]
    public void Without_a_geocode_a_gps_point_is_checked_against_its_locality()
    {
        var withoutGeocode = AtTheShop with { MetresFromAddress = null };

        Assert.Null(ReasonOf(withoutGeocode));
        Assert.Equal(LocationReviewReasons.GpsUnchecked, ReasonOf(withoutGeocode with { IsInLocality = false }));
    }

    [Fact]
    public void A_point_found_from_the_address_is_never_compared_with_itself()
    {
        var geocoded = AtTheShop with { MetresFromAddress = null, IsInLocality = false };

        Assert.Null(ReasonOf(geocoded, LocationSources.GeocodedAddress));
    }

    [Fact]
    public void A_shop_past_draft_moved_far_waits_for_staff_before_anything_else()
    {
        // Security review ST-051 S-1: the change limit and the address check come after. Design §31 (architect F1):
        // every status but DRAFT, so a hidden shop moved far is checked too; a draft has nothing public to protect.
        var movedFar = AtTheShop with { MetresMoved = 301, RecentChanges = 5, MetresFromAddress = 900 };

        Assert.Equal(LocationReviewReasons.MovedFar, ReasonOf(movedFar, isDraft: false));
        Assert.Equal(LocationReviewReasons.ChangeLimit, ReasonOf(movedFar, isDraft: true));
        Assert.Null(ReasonOf(AtTheShop with { MetresMoved = 300 }, isDraft: false));
    }

    [Fact]
    public void The_change_past_the_monthly_limit_waits_for_staff()
    {
        // 01 §4.4: three changes in 30 days; the fourth is checked.
        Assert.Null(ReasonOf(AtTheShop with { RecentChanges = 2 }, LocationSources.GeocodedAddress));
        Assert.Equal(LocationReviewReasons.ChangeLimit,
            ReasonOf(AtTheShop with { RecentChanges = 3 }, LocationSources.GeocodedAddress));
    }
}
