using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 1: the API-40.6/40.7 request checks (01 §4.4, DEC-032; design §5, §13; security review ST-051 S-2,
/// S-6): text fields, a shop's public location, a service-area provider's private address (LOC-05).
/// </summary>
public sealed class BranchRequestRulesTests
{
    private static readonly ShopLocationOptions Options = new();
    private static readonly Guid BusinessId = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid LocalityId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private static readonly PublicLocationInput Gps =
        new("12, 80 Feet Road", LocationSources.OwnerGps, 12.935, 77.624, 20);

    private static readonly PrivateAddressInput Home = new(" 4, 2nd Cross ", null, " Near the temple ", "560034",
        null, null);

    private static CreateBranchRequest Storefront(PublicLocationInput? location = null) => new(BusinessId,
        "Meera Tailoring", null, LocationTypes.Storefront, location ?? Gps, null, LocalityId, "560034");

    private static CreateBranchRequest ServiceArea(PrivateAddressInput? address = null) => new(BusinessId,
        "Ravi Plumbing", null, LocationTypes.ServiceAreaOnly, null, address ?? Home, LocalityId, null);

    private static readonly BranchBeforePatch Shop = new("Meera Tailoring", "ಮೀರಾ", LocationTypes.Storefront,
        "12, 80 Feet Road", LocalityId, "560034");

    private static readonly BranchBeforePatch Plumber = new("Ravi Plumbing", null, LocationTypes.ServiceAreaOnly,
        null, LocalityId, null);

    private static void AssertFails(Result<BranchPlan> plan, string code)
    {
        Assert.False(plan.IsSuccess);
        Assert.Equal(code, plan.Error.Code);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void A_create_names_its_business_its_name_and_its_location_type(bool withoutBusiness, bool withoutName,
        bool withoutType)
    {
        var request = Storefront() with
        {
            BusinessId = withoutBusiness ? null : BusinessId,
            Name = withoutName ? null : "Meera Tailoring",
            LocationType = withoutType ? null : LocationTypes.Storefront
        };

        AssertFails(BranchRequestRules.ForCreate(request, Options), ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void An_unknown_location_type_is_refused()
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront() with { LocationType = "KIOSK" }, Options),
            ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_shop_located_by_gps_keeps_the_phones_point_and_accuracy()
    {
        var plan = BranchRequestRules.ForCreate(Storefront() with { Name = "  Meera Tailoring  " }, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal("Meera Tailoring", plan.Value.Texts.Name);
        Assert.Equal(new PublicLocationPlan("12, 80 Feet Road", LocationSources.OwnerGps, new GeoPoint(12.935, 77.624),
            20), plan.Value.PublicLocation);
        Assert.Null(plan.Value.PrivateAddress);
        Assert.Equal(LocalityId, plan.Value.LocalityId);
    }

    [Fact]
    public void A_hybrid_branch_shows_its_shop_like_a_storefront()
    {
        var plan = BranchRequestRules.ForCreate(Storefront() with { LocationType = LocationTypes.Hybrid }, Options);

        Assert.True(plan.IsSuccess);
        Assert.NotNull(plan.Value.PublicLocation);
    }

    [Fact]
    public void An_address_only_location_sends_no_point_and_the_server_finds_it()
    {
        // Security review ST-051 S-2: the server geocodes; a point sent with the address is refused, not trusted.
        var address = new PublicLocationInput("12, 80 Feet Road", LocationSources.GeocodedAddress, null, null, null);

        var plan = BranchRequestRules.ForCreate(Storefront(address), Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal(new PublicLocationPlan("12, 80 Feet Road", LocationSources.GeocodedAddress, null, null),
            plan.Value.PublicLocation);
    }

    [Theory]
    [InlineData(12.9, null, null)]
    [InlineData(null, 77.6, null)]
    [InlineData(null, null, 20)]
    public void An_address_only_location_with_any_part_of_a_point_is_refused(double? lat, double? lon, int? accuracy)
    {
        var address = new PublicLocationInput("12, 80 Feet Road", LocationSources.GeocodedAddress, lat, lon, accuracy);

        AssertFails(BranchRequestRules.ForCreate(Storefront(address), Options), ErrorCodes.ValidationFailed);
    }

    [Theory]
    [InlineData(null, 77.6, 20)]
    [InlineData(12.9, null, 20)]
    [InlineData(12.9, 77.6, null)]
    [InlineData(91.0, 77.6, 20)]
    [InlineData(12.9, 181.0, 20)]
    [InlineData(12.9, 77.6, -1)]
    public void A_gps_location_needs_a_point_in_range_and_its_accuracy(double? lat, double? lon, int? accuracy)
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront(Gps with { Lat = lat, Lon = lon, AccuracyM = accuracy }),
            Options), ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_gps_fix_worse_than_the_limit_is_refused_so_the_phone_tries_again()
    {
        // 01 §4.4: 100 m is the limit; exactly 100 m passes.
        AssertFails(BranchRequestRules.ForCreate(Storefront(Gps with { AccuracyM = 101 }), Options),
            ProviderErrors.LocationAccuracyTooLowCode);
        Assert.True(BranchRequestRules.ForCreate(Storefront(Gps with { AccuracyM = 100 }), Options).IsSuccess);
    }

    [Theory]
    [InlineData("GOOGLE_PIN")]
    [InlineData(null)]
    public void A_location_source_other_than_gps_or_address_is_refused(string? source)
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront(Gps with { Source = source }), Options),
            ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_shop_location_needs_its_address_text()
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront(Gps with { AddressText = "  " }), Options),
            ErrorCodes.ValidationFailed);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_shop_needs_its_locality_and_pincode(bool withoutLocality, bool withoutPincode)
    {
        var request = Storefront() with
        {
            LocalityId = withoutLocality ? null : LocalityId,
            Pincode = withoutPincode ? null : "560034"
        };

        AssertFails(BranchRequestRules.ForCreate(request, Options), ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_new_shop_needs_its_location()
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront() with { PublicLocation = null }, Options),
            ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_shop_has_no_private_address()
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront() with { PrivateAddress = Home }, Options),
            ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_service_area_provider_keeps_its_address_private_and_trimmed()
    {
        var plan = BranchRequestRules.ForCreate(ServiceArea(), Options);

        Assert.True(plan.IsSuccess);
        Assert.Null(plan.Value.PublicLocation);
        Assert.Equal(new PrivateAddressDto("4, 2nd Cross", null, "Near the temple", "560034", null, null),
            plan.Value.PrivateAddress);
    }

    [Fact]
    public void A_service_area_provider_shows_no_public_location_or_pincode()
    {
        // LOC-05: nothing of a service-area provider's own place is public.
        AssertFails(BranchRequestRules.ForCreate(ServiceArea() with { PublicLocation = Gps }, Options),
            ProviderErrors.PublicLocationNotAllowedCode);
        AssertFails(BranchRequestRules.ForCreate(ServiceArea() with { Pincode = "560034" }, Options),
            ProviderErrors.PublicLocationNotAllowedCode);
    }

    [Fact]
    public void A_new_service_area_branch_needs_its_private_address()
    {
        AssertFails(BranchRequestRules.ForCreate(ServiceArea() with { PrivateAddress = null }, Options),
            ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_service_area_branch_needs_a_locality_or_a_point_to_find_one()
    {
        AssertFails(BranchRequestRules.ForCreate(ServiceArea() with { LocalityId = null }, Options),
            ErrorCodes.ValidationFailed);

        var withPoint = BranchRequestRules.ForCreate(
            ServiceArea(Home with { Lat = 12.93, Lon = 77.62 }) with { LocalityId = null }, Options);

        Assert.True(withPoint.IsSuccess);
        Assert.Null(withPoint.Value.LocalityId);
        Assert.Equal(12.93, withPoint.Value.PrivateAddress!.Lat);
    }

    [Fact]
    public void A_bad_private_address_is_refused()
    {
        AssertFails(BranchRequestRules.ForCreate(ServiceArea(Home with { Pincode = "110001" }), Options),
            ErrorCodes.ValidationFailed);
    }

    [Theory]
    [InlineData("M")]
    [InlineData("Shop\nCall 98450 12345")]
    public void The_branch_texts_are_checked(string name)
    {
        AssertFails(BranchRequestRules.ForCreate(Storefront() with { Name = name }, Options),
            ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_patch_keeps_what_it_doesnt_name()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest("Meera Tailors", null, null, null, null, null,
            null), Shop, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal(new BranchTexts("Meera Tailors", "ಮೀರಾ", "12, 80 Feet Road", "560034"), plan.Value.Texts);
        Assert.Equal(LocationTypes.Storefront, plan.Value.LocationType);
        Assert.Null(plan.Value.PublicLocation);
        Assert.Equal(LocalityId, plan.Value.LocalityId);
    }

    [Fact]
    public void A_patch_with_a_new_location_checks_it()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, LocationTypes.Storefront, Gps,
            null, null, null), Shop, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal(new GeoPoint(12.935, 77.624), plan.Value.PublicLocation!.GpsPoint);
    }

    [Fact]
    public void A_patch_keeps_the_shop_address_when_its_location_sends_none()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null,
            Gps with { AddressText = null }, null, null, null), Shop, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal("12, 80 Feet Road", plan.Value.PublicLocation!.AddressText);
    }

    [Fact]
    public void A_patch_may_move_a_shop_to_another_locality_and_pincode_with_its_new_location()
    {
        var otherLocality = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, Gps, null, otherLocality,
            "560095"), Shop, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal(otherLocality, plan.Value.LocalityId);
        Assert.Equal("560095", plan.Value.Texts.Pincode);
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-0000000000a2", null)]
    [InlineData(null, "560095")]
    public void A_shops_new_locality_or_pincode_needs_its_location_checked_again(string? localityId, string? pincode)
    {
        // Architect review ST-051 §11: the stored point would otherwise stay unchecked against the new locality.
        var request = new UpdateBranchRequest(null, null, null, null, null,
            localityId is null ? null : Guid.Parse(localityId), pincode);

        AssertFails(BranchRequestRules.ForUpdate(request, Shop, Options), ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_shop_without_a_locality_yet_gets_one_with_its_location()
    {
        // A claimed listing can reach its owner without a locality (ST-050).
        var otherLocality = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
        var withoutLocality = Shop with { LocalityId = null };

        AssertFails(BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, null, null,
            otherLocality, null), withoutLocality, Options), ErrorCodes.ValidationFailed);
        Assert.True(BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, Gps, null, otherLocality,
            null), withoutLocality, Options).IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("110001")]
    public void A_blank_or_wrong_pincode_in_a_patch_gets_the_pincodes_own_message(string pincode)
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, null, null, null, pincode),
            Shop, Options);

        AssertFails(plan, ErrorCodes.ValidationFailed);
        Assert.Contains("Bengaluru pincode", plan.Error?.Message);
    }

    [Fact]
    public void Naming_the_same_locality_and_pincode_is_no_move()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, null, null, LocalityId,
            " 560034 "), Shop, Options);

        Assert.True(plan.IsSuccess);
    }

    [Fact]
    public void A_service_area_branch_may_change_its_locality_alone()
    {
        var otherLocality = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, null, null, otherLocality,
            null), Plumber, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal(otherLocality, plan.Value.LocalityId);
    }

    [Fact]
    public void A_patch_naming_every_text_replaces_them_all()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest("Meera Tailors", "ಮೀರಾ ಟೈಲರ್ಸ್", null,
            Gps with { AddressText = "1, 100 Feet Road" }, null, null, "560095"), Shop, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal(new BranchTexts("Meera Tailors", "ಮೀರಾ ಟೈಲರ್ಸ್", "1, 100 Feet Road", "560095"),
            plan.Value.Texts);
    }

    [Fact]
    public void A_patch_cant_change_the_location_type()
    {
        // Design §13: a shop that starts or stops showing its address is a new branch.
        AssertFails(BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, LocationTypes.ServiceAreaOnly,
            null, null, null, null), Shop, Options), ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_service_area_patch_without_an_address_keeps_the_one_stored()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest("Ravi Plumbers", null, null, null, null, null,
            null), Plumber, Options);

        Assert.True(plan.IsSuccess);
        Assert.Null(plan.Value.PrivateAddress);
    }

    [Fact]
    public void A_service_area_patch_may_replace_its_address()
    {
        var plan = BranchRequestRules.ForUpdate(new UpdateBranchRequest(null, null, null, null,
            Home with { Line1 = "9, 5th Main" }, null, null), Plumber, Options);

        Assert.True(plan.IsSuccess);
        Assert.Equal("9, 5th Main", plan.Value.PrivateAddress!.Line1);
    }
}
