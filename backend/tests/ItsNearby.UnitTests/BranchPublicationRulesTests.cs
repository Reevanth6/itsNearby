using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 4a: API-40.13's publish check, API-40.14's reason codes (DEC-051) and the fields a patch names in
/// <c>BranchUpdated</c> (EVT-09; design §16.2).
/// </summary>
public sealed class BranchPublicationRulesTests
{
    private static readonly PublishFacts Ready = new()
    {
        VerificationStatus = VerificationStatuses.Verified,
        PublicationStatus = BusinessPublication.Draft,
        OperationalStatus = "ACTIVE",
        BranchStatus = BranchStatuses.Draft,
        LocationType = LocationTypes.Hybrid,
        HasPublicPoint = true,
        PublicPhones = 1,
        ServiceAreas = 1,
        HoursRows = 7
    };

    private static readonly BranchRow Before = new()
    {
        Name = "Meera Tailoring",
        NameKn = "ಮೀರಾ",
        LocationType = LocationTypes.Storefront,
        Status = BranchStatuses.Published,
        PublicLat = 12.935,
        PublicLon = 77.624,
        PublicAddressText = "12, 80 Feet Road",
        LocalityId = Guid.Parse("00000000-0000-0000-0000-0000000000a1"),
        Pincode = "560034"
    };

    private static IEnumerable<string> CodesOf(PublishFacts facts) =>
        PublishCheck.ErrorsOf(facts).Select(error => error.Code);

    [Fact]
    public void A_ready_branch_passes_and_a_published_business_may_publish_more_branches()
    {
        Assert.Empty(PublishCheck.ErrorsOf(Ready));
        Assert.Empty(PublishCheck.ErrorsOf(Ready with { PublicationStatus = BusinessPublication.Published }));
        Assert.Empty(PublishCheck.WarningsOf(Ready));
    }

    [Theory]
    [InlineData("UNVERIFIED")]
    [InlineData("PENDING")]
    [InlineData("REVOKED")]
    public void An_unverified_business_cant_publish(string verificationStatus)
    {
        // DEC-051: listings loaded unverified are ST-083's, not this endpoint's.
        var error = Assert.Single(PublishCheck.ErrorsOf(Ready with { VerificationStatus = verificationStatus }));

        Assert.Equal(new FieldError("business", "business_not_verified",
            "The business must be verified before its branches are published."), error);
    }

    [Theory]
    [InlineData("HIDDEN", "ACTIVE")]
    [InlineData("ARCHIVED", "ACTIVE")]
    [InlineData("PUBLISHED", "SUSPENDED")]
    public void A_hidden_archived_or_suspended_business_cant_publish(string publicationStatus,
        string operationalStatus)
    {
        var facts = Ready with { PublicationStatus = publicationStatus, OperationalStatus = operationalStatus };

        Assert.Equal(["business_not_publishable"], CodesOf(facts));
        Assert.Equal("business", PublishCheck.ErrorsOf(facts)[0].Field);
    }

    [Fact]
    public void A_suspended_branch_waits_for_staff_but_a_hidden_one_may_publish_again()
    {
        Assert.Equal(["branch_not_publishable"], CodesOf(Ready with { BranchStatus = BranchStatuses.Suspended }));
        Assert.Equal("status", PublishCheck.ErrorsOf(Ready with { BranchStatus = BranchStatuses.Suspended })[0].Field);
        Assert.Empty(PublishCheck.ErrorsOf(Ready with { BranchStatus = BranchStatuses.Hidden }));
    }

    [Fact]
    public void Customers_need_a_public_phone()
    {
        var error = Assert.Single(PublishCheck.ErrorsOf(Ready with { PublicPhones = 0 }));

        Assert.Equal(("contacts", "public_phone_missing"), (error.Field, error.Code));
    }

    [Theory]
    [InlineData(LocationTypes.Storefront, false, 0, "public_location_missing")]
    [InlineData(LocationTypes.Hybrid, false, 1, "public_location_missing")]
    [InlineData(LocationTypes.Hybrid, true, 0, "service_area_missing")]
    [InlineData(LocationTypes.ServiceAreaOnly, false, 0, "service_area_missing")]
    public void Each_kind_of_branch_needs_its_own_location(string locationType, bool hasPublicPoint,
        int serviceAreas, string code)
    {
        // A shop needs its point; a service provider its areas; a hybrid both (01 §4.4).
        var facts = Ready with
        {
            LocationType = locationType,
            HasPublicPoint = hasPublicPoint,
            ServiceAreas = serviceAreas
        };

        Assert.Equal([code], CodesOf(facts));
    }

    [Fact]
    public void A_shop_needs_no_areas_and_a_service_provider_no_point()
    {
        Assert.Empty(PublishCheck.ErrorsOf(Ready with { LocationType = LocationTypes.Storefront, ServiceAreas = 0 }));
        Assert.Empty(PublishCheck.ErrorsOf(Ready with
        {
            LocationType = LocationTypes.ServiceAreaOnly,
            HasPublicPoint = false
        }));
    }

    [Fact]
    public void A_location_under_review_blocks_publishing()
    {
        // Design §5, §16.1: staff check it first (slice 5); a phone change waiting for staff doesn't block.
        var error = Assert.Single(PublishCheck.ErrorsOf(Ready with { IsLocationUnderReview = true }));

        Assert.Equal(("publicLocation", "location_under_review"), (error.Field, error.Code));
    }

    [Fact]
    public void Every_failing_check_is_listed_at_once_in_a_fixed_order()
    {
        var facts = new PublishFacts
        {
            VerificationStatus = "UNVERIFIED",
            PublicationStatus = "HIDDEN",
            OperationalStatus = "ACTIVE",
            BranchStatus = BranchStatuses.Suspended,
            LocationType = LocationTypes.Hybrid,
            IsLocationUnderReview = true
        };

        Assert.Equal(["business_not_verified", "business_not_publishable", "branch_not_publishable",
            "public_phone_missing", "public_location_missing", "service_area_missing", "location_under_review"],
            CodesOf(facts));
    }

    [Fact]
    public void Missing_hours_are_a_warning_not_an_error()
    {
        var facts = Ready with { HoursRows = 0 };

        Assert.Empty(PublishCheck.ErrorsOf(facts));
        Assert.Equal(new FieldError("hours", "hours_missing", "Add opening hours so customers know when to come."),
            Assert.Single(PublishCheck.WarningsOf(facts)));
    }

    [Theory]
    [InlineData("TEMPORARILY_CLOSED")]
    [InlineData("UPDATING_DETAILS")]
    [InlineData("OTHER")]
    public void An_unpublish_reason_is_one_of_its_codes(string reason)
    {
        Assert.Equal(reason, BranchReasons.Check(reason, BranchReasons.Unpublish).Value);
    }

    [Theory]
    [InlineData("CLOSED_PERMANENTLY")]
    [InlineData("MOVED")]
    [InlineData("DUPLICATE")]
    [InlineData("OTHER")]
    public void An_archive_reason_is_one_of_its_codes(string reason)
    {
        Assert.Equal(reason, BranchReasons.Check(reason, BranchReasons.Archive).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("other")]
    [InlineData("MOVED")]
    [InlineData("We are closing for Diwali")]
    public void Anything_else_is_a_400_naming_the_codes(string? reason)
    {
        // DEC-051: codes only, so no free text reaches the audit; MOVED is an archive reason, not an unpublish one.
        var result = BranchReasons.Check(reason, BranchReasons.Unpublish);

        Assert.False(result.IsSuccess);
        Assert.Equal((ErrorCodes.ValidationFailed, 400), (result.Error.Code, result.Error.Status));
        Assert.Equal("reason must be one of OTHER, TEMPORARILY_CLOSED, UPDATING_DETAILS.", result.Error.Message);
    }

    [Fact]
    public void A_patch_that_changes_nothing_public_names_no_field()
    {
        // LOC-05: the private address is never named, and a location left pending for staff changes nothing public.
        var pending = Before with { LocationReviewReason = "MOVED_FAR", PendingLat = 12.95, PendingLon = 77.62 };

        Assert.Empty(BranchEventWriter.ChangedByPatch(Before, pending, areasFollowed: false));
    }

    [Fact]
    public void A_patch_names_each_public_field_it_changed_once()
    {
        var after = Before with
        {
            Name = "Meera Tailors",
            NameKn = null,
            PublicLat = 12.936,
            LocalityId = Guid.NewGuid(),
            Pincode = "560095"
        };

        Assert.Equal([BranchChangedFields.Name, BranchChangedFields.NameKn, BranchChangedFields.Location,
            BranchChangedFields.Locality, BranchChangedFields.ServiceAreas],
            BranchEventWriter.ChangedByPatch(Before, after, areasFollowed: true));
    }

    [Theory]
    [InlineData(12.936, 77.624, "12, 80 Feet Road")]
    [InlineData(12.935, 77.625, "12, 80 Feet Road")]
    [InlineData(12.935, 77.624, "14, 80 Feet Road")]
    public void A_new_point_or_shop_address_is_a_location_change(double lat, double lon, string addressText)
    {
        var after = Before with { PublicLat = lat, PublicLon = lon, PublicAddressText = addressText };

        Assert.Equal([BranchChangedFields.Location], BranchEventWriter.ChangedByPatch(Before, after, false));
    }

    [Fact]
    public void A_new_locality_alone_is_a_locality_change()
    {
        Assert.Equal([BranchChangedFields.Locality],
            BranchEventWriter.ChangedByPatch(Before, Before with { LocalityId = Guid.NewGuid() }, false));
        Assert.Equal([BranchChangedFields.Locality],
            BranchEventWriter.ChangedByPatch(Before with { LocalityId = null }, Before, false));
        Assert.Empty(BranchEventWriter.ChangedByPatch(Before with { LocalityId = null },
            Before with { LocalityId = null }, false));
    }

    [Fact]
    public void A_new_pincode_alone_is_a_locality_change()
    {
        Assert.Equal([BranchChangedFields.Locality],
            BranchEventWriter.ChangedByPatch(Before, Before with { Pincode = "560095" }, false));
    }
}
