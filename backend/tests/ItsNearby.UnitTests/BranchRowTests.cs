using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-051: a branch row as its owner reads it (API-40.7; design §12, §13).</summary>
public sealed class BranchRowTests
{
    private static readonly BranchRow Row = new()
    {
        Id = Guid.Parse("00000000-0000-0000-0000-0000000000c1"),
        BusinessId = Guid.Parse("00000000-0000-0000-0000-0000000000b1"),
        Name = "Meera Tailoring",
        NameKn = "ಮೀರಾ",
        LocationType = LocationTypes.Storefront,
        Status = BranchStatuses.Draft,
        PublicLat = 12.935,
        PublicLon = 77.624,
        PublicAddressText = "12, 80 Feet Road",
        LocalityId = Guid.Parse("00000000-0000-0000-0000-0000000000a1"),
        Pincode = "560034",
        LocationSource = LocationSources.OwnerGps,
        LocationAccuracyM = 20,
        LocationConfirmedAt = new DateTime(2026, 12, 16, 5, 0, 0, DateTimeKind.Unspecified),
        Version = 3
    };

    private static readonly BranchSchedule NoSchedule = new([], [], null, LiveStatusTags.NoStatus);

    [Fact]
    public void The_editors_hours_special_hours_and_live_status_are_carried_as_read()
    {
        // ST-053 design §14, architect F8: API-40.7 GET carries what the hours and live-status editors start from.
        var schedule = new BranchSchedule([new RegularHoursDto("OPENING", 1, "09:00", "24:00")],
            [new ProviderSpecialHoursDto(Guid.Parse("00000000-0000-0000-0000-0000000000e1"), new DateOnly(2026, 12, 25),
                new DateOnly(2026, 12, 25), "CLOSED", null, null, "Christmas")],
            new BranchLiveStatusDto("BUSY", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(2), false),
            "s621355968000000000");

        var branch = Row.ToDto(null, [], [], schedule);

        Assert.Same(schedule.RegularHours, branch.RegularHours);
        Assert.Same(schedule.SpecialHours, branch.SpecialHours);
        Assert.Same(schedule.LiveStatus, branch.LiveStatus);
        Assert.Equal("s621355968000000000", branch.LiveStatusTag);
    }

    [Fact]
    public void A_gps_location_is_confirmed_in_utc_and_not_approximate()
    {
        var branch = Row.ToDto(null, [], [], NoSchedule);

        Assert.Equal(new LocationDto(12.935, 77.624, "12, 80 Feet Road"), branch.PublicLocation);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 5, 0, 0, TimeSpan.Zero), branch.LocationConfirmedAt);
        Assert.False(branch.IsLocationApproximate);
        Assert.Null(branch.LocationReview);
        Assert.Equal(3, branch.Version);
    }

    [Fact]
    public void A_location_found_from_the_address_is_approximate_until_confirmed()
    {
        // Design §12: the app shows "~{km} km" for it.
        var branch = (Row with { LocationSource = LocationSources.GeocodedAddress, LocationConfirmedAt = null })
            .ToDto(null, [], [], NoSchedule);

        Assert.True(branch.IsLocationApproximate);
        Assert.Null(branch.LocationConfirmedAt);
    }

    [Fact]
    public void A_location_waiting_for_staff_shows_why_and_the_pending_point()
    {
        var waiting = Row with
        {
            Status = BranchStatuses.Published,
            LocationReviewReason = LocationReviewReasons.MovedFar,
            PendingLat = 12.97,
            PendingLon = 77.64,
            PendingAddressText = "1, 100 Feet Road",
            PendingLocalityId = Guid.Parse("00000000-0000-0000-0000-0000000000a2"),
            PendingPincode = "560038",
            PendingLocationSource = LocationSources.GeocodedAddress
        };

        var branch = waiting.ToDto(null, [], [], NoSchedule);

        // Design §31 (architect F10): the locality, pincode and source wait with the point; the public ones stay.
        Assert.True(waiting.IsPublished);
        Assert.False(waiting.IsDraft);
        Assert.True(waiting.HasPendingLocation);
        Assert.Equal(new LocationReviewDto(LocationReviewReasons.MovedFar, new PendingLocationDto(12.97, 77.64,
            "1, 100 Feet Road", Guid.Parse("00000000-0000-0000-0000-0000000000a2"), "560038",
            LocationSources.GeocodedAddress)), branch.LocationReview);
        Assert.Equal(Row.LocalityId, branch.LocalityId);
        Assert.Equal("560034", branch.Pincode);
    }

    [Fact]
    public void A_review_of_a_draft_point_has_nothing_pending()
    {
        var flagged = Row with { LocationReviewReason = LocationReviewReasons.GpsUnchecked, PendingLon = 77.6 };

        var branch = flagged.ToDto(null, [], [], NoSchedule);

        Assert.Equal(new LocationReviewDto(LocationReviewReasons.GpsUnchecked, null), branch.LocationReview);
        Assert.True(flagged.IsDraft);
        Assert.False(flagged.HasPendingLocation);
        // A latitude without its longitude is no point either.
        var halfPoint = flagged with { PendingLat = 12.9, PendingLon = null };
        Assert.Null(halfPoint.ToDto(null, [], [], NoSchedule).LocationReview!.Pending);
    }

    [Fact]
    public void A_service_area_branch_has_no_public_location_and_carries_its_private_address()
    {
        var address = new PrivateAddressDto("4, 2nd Cross", null, null, "560034", null, null);
        var row = Row with
        {
            LocationType = LocationTypes.ServiceAreaOnly,
            PublicLat = null,
            PublicLon = 77.6,
            Pincode = null,
            LocationSource = null,
            LocationConfirmedAt = null
        };

        var branch = row.ToDto(address, [], [], NoSchedule);

        Assert.False(row.IsPublished);
        Assert.Null(branch.PublicLocation);
        Assert.Same(address, branch.PrivateAddress);
    }

    [Fact]
    public void A_patch_starts_from_the_row()
    {
        Assert.Equal(new BranchBeforePatch("Meera Tailoring", "ಮೀರಾ", LocationTypes.Storefront, "12, 80 Feet Road",
            Row.LocalityId, "560034"), Row.BeforePatch());
    }

    [Theory]
    [InlineData(LocationTypes.Storefront, true)]
    [InlineData(LocationTypes.Hybrid, true)]
    [InlineData(LocationTypes.ServiceAreaOnly, false)]
    public void Only_a_service_area_branch_has_no_public_point(string locationType, bool hasPublicPoint)
    {
        Assert.Equal(hasPublicPoint, LocationTypes.HasPublicPoint(locationType));
    }
}
