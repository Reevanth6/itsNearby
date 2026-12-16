using System.Data.Common;
using ItsNearby.Adapters;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 1: which locations staff check first (01 §4.4; design §13; security review ST-051 S-1, S-2), the
/// "ShopLocation" limits, and a branch row as its owner reads it.
/// </summary>
public sealed class LocationReviewTests
{
    private static readonly ShopLocationOptions Options = new();

    /// <summary>A GPS point at its address, in its locality, never moved.</summary>
    private static readonly LocationFacts AtTheShop = new(IsInRegion: true, MetresFromAddress: 20,
        IsInLocality: true, MetresMoved: null, RecentChanges: 0);

    private static string? ReasonOf(LocationFacts facts, string source = LocationSources.OwnerGps,
        bool isPublished = false) => LocationChecks.ReviewReasonOf(facts, source, isPublished, Options);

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
        var unchecked_ = AtTheShop with { MetresFromAddress = null };

        Assert.Null(ReasonOf(unchecked_));
        Assert.Equal(LocationReviewReasons.GpsUnchecked, ReasonOf(unchecked_ with { IsInLocality = false }));
    }

    [Fact]
    public void A_point_found_from_the_address_is_never_compared_with_itself()
    {
        var geocoded = AtTheShop with { MetresFromAddress = null, IsInLocality = false };

        Assert.Null(ReasonOf(geocoded, LocationSources.GeocodedAddress));
    }

    [Fact]
    public void A_published_shop_moved_far_waits_for_staff_before_anything_else()
    {
        // Security review ST-051 S-1: the change limit and the address check come after.
        var movedFar = AtTheShop with { MetresMoved = 301, RecentChanges = 5, MetresFromAddress = 900 };

        Assert.Equal(LocationReviewReasons.MovedFar, ReasonOf(movedFar, isPublished: true));
        Assert.Equal(LocationReviewReasons.ChangeLimit, ReasonOf(movedFar, isPublished: false));
        Assert.Null(ReasonOf(AtTheShop with { MetresMoved = 300 }, isPublished: true));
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

public sealed class ShopLocationOptionsTests
{
    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(value =>
            new KeyValuePair<string, string?>($"{ShopLocationOptions.Section}:{value.Key}", value.Value))).Build();

    [Fact]
    public void Without_a_section_the_01_section_4_4_defaults_apply()
    {
        var options = ShopLocationOptions.From(Configuration());

        Assert.Equal(100, options.MaxGpsAccuracyMeters);
        Assert.Equal(300, options.AddressMismatchReviewMeters);
        Assert.Equal(3, options.BranchLocationChangesPer30Days);
        Assert.Equal(20, options.GeocodeRequestsPerUserPerDay);
        Assert.Equal(50, options.MaxBranchesPerBusiness);
    }

    [Fact]
    public void The_section_sets_each_limit()
    {
        var options = ShopLocationOptions.From(Configuration(("MaxGpsAccuracyMeters", "50"),
            ("AddressMismatchReviewMeters", "250"), ("BranchLocationChangesPer30Days", "2"),
            ("GeocodeRequestsPerUserPerDay", "10"), ("MaxBranchesPerBusiness", "5")));

        Assert.Equal((50, 250, 2, 10, 5), (options.MaxGpsAccuracyMeters, options.AddressMismatchReviewMeters,
            options.BranchLocationChangesPer30Days, options.GeocodeRequestsPerUserPerDay,
            options.MaxBranchesPerBusiness));
    }

    [Theory]
    [InlineData("MaxGpsAccuracyMeters")]
    [InlineData("AddressMismatchReviewMeters")]
    [InlineData("BranchLocationChangesPer30Days")]
    [InlineData("GeocodeRequestsPerUserPerDay")]
    [InlineData("MaxBranchesPerBusiness")]
    public void A_limit_of_zero_stops_the_start(string key)
    {
        Assert.Throws<InvalidOperationException>(() => ShopLocationOptions.From(Configuration((key, "0"))));
    }
}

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

    [Fact]
    public void A_gps_location_is_confirmed_in_utc_and_not_approximate()
    {
        var branch = Row.ToDto(null);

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
            .ToDto(null);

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
            PendingAddressText = "1, 100 Feet Road"
        };

        var branch = waiting.ToDto(null);

        Assert.True(waiting.IsPublished);
        Assert.Equal(new LocationReviewDto(LocationReviewReasons.MovedFar, new LocationDto(12.97, 77.64,
            "1, 100 Feet Road")), branch.LocationReview);
    }

    [Fact]
    public void A_review_of_a_draft_point_has_nothing_pending()
    {
        var branch = (Row with { LocationReviewReason = LocationReviewReasons.GpsUnchecked, PendingLat = 12.9 })
            .ToDto(null);

        Assert.Equal(new LocationReviewDto(LocationReviewReasons.GpsUnchecked, null), branch.LocationReview);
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

        var branch = row.ToDto(address);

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

/// <summary>ST-051: the 03 §4.5 permission check (design §3, §13; security review ST-051 S-5).</summary>
public sealed class ProviderScopeTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid BranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid OtherBranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly ScopedBusiness Draft = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), Caller,
        "UNVERIFIED");

    private sealed class FakeRoles(IReadOnlyList<ProviderRole> roles, bool hasOwner) : IProviderRoles
    {
        public Task<IReadOnlyList<ProviderRole>> RolesOnAsync(DbConnection connection,
            DbTransaction? transaction, Guid userId, Guid businessId, CancellationToken ct) =>
            Task.FromResult(roles);

        public Task<bool> HasOwnerAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
            CancellationToken ct) => Task.FromResult(hasOwner);
    }

    private static Task<bool> AllowsAsync(ProviderRole[] roles, ScopeCheck check, bool hasOwner = true) =>
        new ProviderScope(new FakeRoles(roles, hasOwner)).AllowsAsync(null!, null, check, CancellationToken.None);

    private static ScopeCheck Check(string permission, Guid? branchId = null, ScopedBusiness? business = null) =>
        new(Caller, business ?? Draft with { CreatedBy = null }, branchId, permission);

    [Theory]
    [InlineData(ProviderPermissions.BusinessProfileEdit)]
    [InlineData(ProviderPermissions.BranchProfileEdit)]
    public async Task An_owner_may_do_everything(string permission)
    {
        Assert.True(await AllowsAsync([new ProviderRole(ProviderRoleNames.Owner, null)], Check(permission, BranchId)));
    }

    [Fact]
    public async Task A_branch_manager_edits_only_their_own_branch()
    {
        ProviderRole[] manager = [new ProviderRole(ProviderRoleNames.BranchManager, BranchId)];

        Assert.True(await AllowsAsync(manager, Check(ProviderPermissions.BranchProfileEdit, BranchId)));
        Assert.False(await AllowsAsync(manager, Check(ProviderPermissions.BranchProfileEdit, OtherBranchId)));
        Assert.False(await AllowsAsync(manager, Check(ProviderPermissions.BranchProfileEdit)));
        Assert.False(await AllowsAsync(manager, Check(ProviderPermissions.BusinessProfileEdit, BranchId)));
        // 03 §2 ck_scope gives every BRANCH_MANAGER a branch; one without grants nothing.
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.BranchManager, null)],
            Check(ProviderPermissions.BranchProfileEdit, BranchId)));
    }

    [Fact]
    public async Task A_catalog_editor_cant_edit_a_branch()
    {
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.CatalogEditor, BranchId)],
            Check(ProviderPermissions.BranchProfileEdit, BranchId)));
    }

    [Fact]
    public async Task A_drafts_creator_may_edit_it_until_someone_owns_it_or_it_is_verified()
    {
        // API-40.6: once a claim is approved and an OWNER exists, the creator's access ends.
        var check = Check(ProviderPermissions.BusinessProfileEdit, business: Draft);

        Assert.True(await AllowsAsync([], check, hasOwner: false));
        Assert.False(await AllowsAsync([], check, hasOwner: true));
        Assert.False(await AllowsAsync([], check with { Business = Draft with { VerificationStatus = "VERIFIED" } },
            hasOwner: false));
        Assert.False(await AllowsAsync([], check with { Business = Draft with { CreatedBy = OtherBranchId } },
            hasOwner: false));
    }
}

/// <summary>ST-051: the server's own geocode of a typed address (security review ST-051 S-2; design §13).</summary>
public sealed class AddressGeocoderTests
{
    private static readonly LocalityForAddress Koramangala = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"),
        "Koramangala", 12.9352, 77.6245);

    private sealed class ScriptedGeocoder(Func<string, IReadOnlyList<GeocodeResult>> answer) : IGeocoder
    {
        public List<string> Texts { get; } = [];

        public Task<IReadOnlyList<GeocodeResult>> GeocodeAsync(string text, string lang, CancellationToken ct)
        {
            Texts.Add(text);
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(answer(text));
        }
    }

    private static AddressGeocoder GeocoderOf(IGeocoder geocoder) =>
        new(geocoder, NullLogger<AddressGeocoder>.Instance);

    [Fact]
    public async Task The_address_is_looked_up_with_its_locality_pincode_and_city_and_the_first_answer_wins()
    {
        var geocoder = new ScriptedGeocoder(_ =>
            [new GeocodeResult(null, "80 Feet Road", 12.93, 77.62, 0.9), new GeocodeResult(null, "Other", 1, 2, 0.1)]);

        var geocode = await GeocoderOf(geocoder).GeocodeAsync("12, 80 Feet Road", Koramangala, "560034",
            CancellationToken.None);

        Assert.Equal(new AddressGeocode(true, new GeoPoint(12.93, 77.62)), geocode);
        Assert.Equal("12, 80 Feet Road, Koramangala, 560034, Bengaluru", Assert.Single(geocoder.Texts));
    }

    [Fact]
    public async Task An_address_without_a_pincode_is_looked_up_without_one()
    {
        var geocoder = new ScriptedGeocoder(_ => []);

        var geocode = await GeocoderOf(geocoder).GeocodeAsync("12, 80 Feet Road", Koramangala, null,
            CancellationToken.None);

        Assert.Equal(new AddressGeocode(true, null), geocode);
        Assert.Equal("12, 80 Feet Road, Koramangala, Bengaluru", Assert.Single(geocoder.Texts));
    }

    [Fact]
    public async Task A_failing_geocoder_is_reported_unavailable_not_thrown()
    {
        var geocoder = new ScriptedGeocoder(_ => throw new HttpRequestException("Photon is down"));

        var geocode = await GeocoderOf(geocoder).GeocodeAsync("12, 80 Feet Road", Koramangala, "560034",
            CancellationToken.None);

        Assert.Same(AddressGeocode.Unavailable, geocode);
    }

    [Fact]
    public async Task A_cancelled_request_stays_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GeocoderOf(new ScriptedGeocoder(_ => []))
            .GeocodeAsync("12, 80 Feet Road", Koramangala, "560034", cancellation.Token));
    }
}
