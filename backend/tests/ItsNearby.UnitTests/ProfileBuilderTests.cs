using System.Globalization;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-040: the public profiles built from their rows (API-21.1, API-21.4): live status (01 §4.7, AC-PROV-06, D037),
/// service areas without a point (LOC-05), categories, the stale-data notice and the guest contact variant (API-21.0).
/// </summary>
public sealed class ProfileBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 6, 30, 0, TimeSpan.Zero);   // Monday 12:00 IST
    private static readonly Guid Plumbing = Guid.Parse("00000000-0000-0000-0000-000000000011");
    private static readonly Guid Electrician = Guid.Parse("00000000-0000-0000-0000-000000000012");
    private static readonly Guid HiddenCategory = Guid.Parse("00000000-0000-0000-0000-000000000013");
    private static readonly Guid[] LocalityIds =
    [
        Guid.Parse("00000000-0000-0000-0000-0000000000a1"), Guid.Parse("00000000-0000-0000-0000-0000000000a2"),
        Guid.Parse("00000000-0000-0000-0000-0000000000a3"), Guid.Parse("00000000-0000-0000-0000-0000000000a4"),
    ];

    private static readonly SearchVocabulary Vocabulary = new(
        [Category(Electrician, "Electrician", "ಎಲೆಕ್ಟ್ರಿಷಿಯನ್"), Category(Plumbing, "Plumbing", "ಪ್ಲಂಬಿಂಗ್")],
        [
            Locality(LocalityIds[0], "Indiranagar", "ಇಂದಿರಾನಗರ"), Locality(LocalityIds[1], "HAL", null),
            Locality(LocalityIds[2], "Domlur", "ದೊಮ್ಮಲೂರು"), Locality(LocalityIds[3], "Ulsoor", "ಹಲಸೂರು"),
        ],
        [],
        new CategoryFreshness(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90)));

    [Fact]
    public void A_current_live_status_is_current_until_it_expires()
    {
        var row = new LiveStatusRow { Status = "AVAILABLE", SetAt = Utc(-60), ExpiresAt = Utc(+60) };

        var status = ProfileBuilder.LiveStatus(row, "MANAGED", Now);

        Assert.Equal(new PublicLiveStatus("AVAILABLE", true, Now.AddMinutes(-60), Now.AddMinutes(60)), status);
    }

    [Fact]
    public void An_expired_live_status_is_still_shown_but_never_current()
    {
        // AC-PROV-06: expired 10 minutes ago; the client says "Status not recently confirmed".
        var row = new LiveStatusRow { Status = "BUSY", SetAt = Utc(-250), ExpiresAt = Utc(-10) };

        var status = ProfileBuilder.LiveStatus(row, "MANAGED", Now);

        Assert.NotNull(status);
        Assert.False(status.IsCurrent);
        Assert.Equal("BUSY", status.Status);
    }

    [Theory]
    [InlineData("UNMANAGED")]
    [InlineData("NEVER_MANAGED")]
    public void A_listing_nobody_manages_shows_no_live_status(string managementStatus)
    {
        // D037: a status nobody keeps current is never shown.
        var row = new LiveStatusRow { Status = "AVAILABLE", SetAt = Utc(-10), ExpiresAt = Utc(+60) };

        Assert.Null(ProfileBuilder.LiveStatus(row, managementStatus, Now));
    }

    [Fact]
    public void A_closed_business_shows_no_live_status()
    {
        // 01 §4.6: closed comes first, so "Available" never stands beside "Temporarily closed" (architect review).
        var closed = Branch("STOREFRONT") with { OperationalStatus = "TEMPORARILY_CLOSED" };
        var rows = Rows(closed) with
        {
            LiveStatus = new LiveStatusRow { Status = "AVAILABLE", SetAt = Utc(-10), ExpiresAt = Utc(+60) },
        };

        Assert.Null(ProfileBuilder.Branch(rows, Vocabulary, "en", Now, []).LiveStatus);
        Assert.NotNull(ProfileBuilder.Branch(rows with { Branch = Branch("STOREFRONT") }, Vocabulary, "en", Now, [])
            .LiveStatus);
    }

    [Fact]
    public void A_branch_without_a_status_shows_none()
    {
        Assert.Null(ProfileBuilder.LiveStatus(null, "MANAGED", Now));
    }

    [Fact]
    public void A_storefront_has_its_location_and_no_service_area()
    {
        var profile = ProfileBuilder.Branch(Rows(Branch("STOREFRONT")), Vocabulary, "en", Now, []);

        Assert.Equal(new PublicLocation(12.97, 77.64, "12 CMH Road", IsApproximate: false), profile.PublicLocation);
        Assert.Null(profile.ServiceArea);
    }

    [Fact]
    public void A_signed_in_reader_gets_directions_to_a_storefront_and_none_without_its_point()
    {
        // ST-053 design §14 (the preview of a draft): a storefront draft may have no point yet (0055
        // ck_point_by_type); its preview then shows no location and offers no Directions.
        var withPoint = ProfileBuilder.Branch(Rows(Branch("STOREFRONT")) with { Contacts = [] }, Vocabulary, "en",
            Now, []);
        var withoutPoint = ProfileBuilder.Branch(
            Rows(Branch("STOREFRONT") with { Lat = null, Lon = null }) with { Contacts = [] }, Vocabulary, "en",
            Now, []);
        var halfPoint = ProfileBuilder.Branch(Rows(Branch("HYBRID") with { Lon = null }) with { Contacts = [] },
            Vocabulary, "en", Now, []);

        Assert.True(withPoint.DirectionsAvailable);
        Assert.Null(withoutPoint.PublicLocation);
        Assert.False(withoutPoint.DirectionsAvailable);
        Assert.Null(halfPoint.PublicLocation);
        Assert.False(halfPoint.DirectionsAvailable);
    }

    [Fact]
    public void A_service_area_providers_point_is_never_shown_even_if_a_row_holds_one()
    {
        // LOC-05, ST-053 security review S-4: the preview reads base tables; the builder still drops the point.
        var branch = Branch("SERVICE_AREA_ONLY") with { Lat = 12.97, Lon = 77.64, PublicAddressText = "4, 2nd Cross" };

        var profile = ProfileBuilder.Branch(Rows(branch) with { Contacts = [] }, Vocabulary, "en", Now, []);

        Assert.Null(profile.PublicLocation);
        Assert.False(profile.DirectionsAvailable);
    }

    [Fact]
    public void A_storefront_found_from_its_address_says_its_location_is_approximate()
    {
        // 01 §4.4, ST-051 UX §12: a point geocoded from the address shows its distance as "~".
        var branch = Branch("STOREFRONT") with { IsLocationApproximate = true };

        var profile = ProfileBuilder.Branch(Rows(branch), Vocabulary, "en", Now, []);

        Assert.Equal(new PublicLocation(12.97, 77.64, "12 CMH Road", IsApproximate: true), profile.PublicLocation);
    }

    [Fact]
    public void A_service_area_provider_has_locality_names_and_a_rounded_radius_and_no_location()
    {
        // LOC-05: generalized only; the summary names three localities, then "…".
        var areas = new[]
        {
            new ServiceAreaRow { Kind = "LOCALITIES", LocalityIds = LocalityIds[..3] },
            new ServiceAreaRow { Kind = "RADIUS", RadiusM = 2500, LocalityIds = [LocalityIds[2], LocalityIds[3]] },
        };

        var profile = ProfileBuilder.Branch(Rows(Branch("SERVICE_AREA_ONLY")) with { ServiceAreas = areas },
            Vocabulary, "en", Now, []);

        Assert.Null(profile.PublicLocation);
        var area = profile.ServiceArea!;
        Assert.Equal("Indiranagar, HAL, Domlur…", area.Summary);
        Assert.Equal(["Indiranagar", "HAL", "Domlur", "Ulsoor"], area.LocalityNames);
        Assert.Equal(3, area.ApproxRadiusKm);
    }

    [Fact]
    public void Service_area_names_follow_the_language_and_fall_back_to_english()
    {
        var areas = new[] { new ServiceAreaRow { Kind = "LOCALITIES", LocalityIds = LocalityIds[..2] } };

        var area = ProfileBuilder.Branch(Rows(Branch("SERVICE_AREA_ONLY")) with { ServiceAreas = areas },
            Vocabulary, "kn", Now, []).ServiceArea!;

        Assert.Equal(["ಇಂದಿರಾನಗರ", "HAL"], area.LocalityNames);
        Assert.Equal("ಇಂದಿರಾನಗರ, HAL", area.Summary);
        Assert.Null(area.ApproxRadiusKm);
    }

    [Fact]
    public void A_service_area_without_localities_names_the_branchs_own_locality()
    {
        // The smallest radius (500 m, HYBRID) still reads as 1 km; a locality the taxonomy doesn't hold is left out.
        var areas = new[] { new ServiceAreaRow { Kind = "RADIUS", RadiusM = 500 } };
        var hybrid = Branch("HYBRID") with { LocalityId = LocalityIds[3] };

        var profile = ProfileBuilder.Branch(Rows(hybrid) with { ServiceAreas = areas }, Vocabulary, "en", Now, []);

        Assert.NotNull(profile.PublicLocation);
        Assert.Equal(["Ulsoor"], profile.ServiceArea!.LocalityNames);
        Assert.Equal(1, profile.ServiceArea.ApproxRadiusKm);

        var unknownLocality = Branch("SERVICE_AREA_ONLY") with { LocalityId = Guid.CreateVersion7() };
        Assert.Empty(ProfileBuilder.Branch(Rows(unknownLocality), Vocabulary, "en", Now, []).ServiceArea!
            .LocalityNames);
        Assert.Empty(ProfileBuilder.Branch(Rows(Branch("SERVICE_AREA_ONLY")), Vocabulary, "en", Now, [])
            .ServiceArea!.LocalityNames);
    }

    [Fact]
    public void Categories_put_the_primary_first_and_leave_out_hidden_ones()
    {
        var links = new[]
        {
            new BusinessCategoryRow { CategoryId = Electrician },
            new BusinessCategoryRow { CategoryId = Plumbing, IsPrimary = true },
            new BusinessCategoryRow { CategoryId = HiddenCategory },
        };

        var profile = ProfileBuilder.Branch(Rows(Branch("STOREFRONT")) with { Categories = links }, Vocabulary, "en",
            Now, []);

        Assert.Equal([new PublicCategory(Plumbing, "Plumbing", "ಪ್ಲಂಬಿಂಗ್"),
            new PublicCategory(Electrician, "Electrician", "ಎಲೆಕ್ಟ್ರಿಷಿಯನ್")], profile.Categories);
    }

    [Fact]
    public void An_unmanaged_listing_carries_a_stale_data_notice()
    {
        // D037: the notice says since when the facts may be out of date; a managed listing has none.
        var unmanaged = Branch("STOREFRONT") with { ManagementStatus = "UNMANAGED", DataStaleSince = Utc(-600) };

        Assert.Equal(new StaleDataNotice(Now.AddMinutes(-600)),
            ProfileBuilder.Branch(Rows(unmanaged), Vocabulary, "en", Now, []).StaleDataNotice);
        Assert.Null(ProfileBuilder.Branch(Rows(Branch("STOREFRONT")), Vocabulary, "en", Now, []).StaleDataNotice);
    }

    [Fact]
    public void Every_reader_gets_the_guest_contact_variant_and_empty_reviews_media_and_offers()
    {
        // API-21.0 until ST-041; reviews ST-070; offers ST-060.
        var profile = ProfileBuilder.Branch(Rows(Branch("STOREFRONT")), Vocabulary, "en", Now, []);

        Assert.Empty(profile.Contacts);
        Assert.Equal("SIGN_IN_REQUIRED", profile.ContactAccess);
        Assert.False(profile.DirectionsAvailable);
        Assert.Null(profile.RatingSummary.Avg);
        Assert.Equal(0, profile.RatingSummary.Count);
        Assert.Equal([0, 0, 0, 0, 0], profile.RatingSummary.Histogram);
        Assert.Empty(profile.Media);
        Assert.Empty(profile.OffersPreview);
        Assert.True(profile.IsVerifiedProvider);
    }

    [Fact]
    public void Hours_list_from_today_and_write_a_whole_day_as_24_00()
    {
        var branchId = Guid.CreateVersion7();
        var weekly = new[] { Hours(branchId, 1, TimeSpan.Zero, TimeSpan.FromHours(24)) };
        var special = new[]
        {
            Special(branchId, "2026-12-13", "CLOSED"),   // yesterday: read for its overnight hours, not listed
            Special(branchId, "2026-12-25", "SPECIAL_HOURS", TimeSpan.FromHours(10), TimeSpan.FromHours(13.5)),
        };

        var rows = Rows(Branch("STOREFRONT")) with { WeeklyHours = weekly, SpecialHours = special };

        var hours = ProfileBuilder.Branch(rows, Vocabulary, "en", Now, []).Hours;

        Assert.Equal([new PublicWeeklyHours("OPENING", 1, "00:00", "24:00")], hours.Regular);
        Assert.Equal([new PublicSpecialHours(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 25), "SPECIAL_HOURS",
            "10:00", "13:30", "Christmas")], hours.Special);
        Assert.True(hours.OpenNow);
        Assert.Equal(new PublicHoursChange(new DateTimeOffset(2026, 12, 14, 18, 30, 0, TimeSpan.Zero), false),
            hours.NextChange);
    }

    [Fact]
    public void A_branch_without_hours_says_so_and_a_closed_business_is_closed()
    {
        var unknown = ProfileBuilder.Branch(Rows(Branch("STOREFRONT")), Vocabulary, "en", Now, []).Hours;
        var closedBranch = Branch("STOREFRONT") with { OperationalStatus = "PERMANENTLY_CLOSED" };
        var closed = ProfileBuilder.Branch(Rows(closedBranch), Vocabulary, "en", Now, []).Hours;

        Assert.Null(unknown.OpenNow);
        Assert.Null(unknown.NextChange);
        Assert.False(closed.OpenNow);
    }

    [Fact]
    public void The_last_update_is_the_latest_of_the_rows_and_the_live_status()
    {
        var branchId = Guid.CreateVersion7();
        var rows = Rows(Branch("STOREFRONT")) with
        {
            WeeklyHours =
                [Hours(branchId, 1, TimeSpan.FromHours(9), TimeSpan.FromHours(18)) with { UpdatedAt = Utc(-30) }],
            SpecialHours = [Special(branchId, "2026-12-25", "CLOSED") with { UpdatedAt = Utc(-20) }],
        };

        Assert.Equal(Now.AddMinutes(-20), ProfileBuilder.Branch(rows, Vocabulary, "en", Now, []).LastUpdatedAt);
        var withStatus = rows with
        {
            LiveStatus = new LiveStatusRow { Status = "AVAILABLE", SetAt = Utc(-5), ExpiresAt = Utc(+60) },
        };
        Assert.Equal(Now.AddMinutes(-5), ProfileBuilder.Branch(withStatus, Vocabulary, "en", Now, []).LastUpdatedAt);
    }

    [Fact]
    public void A_business_lists_its_branches_with_open_now_and_their_locality()
    {
        var openBranch = Guid.CreateVersion7();
        var unknownHours = Guid.CreateVersion7();
        var rows = new BusinessProfileRows(
            new PublicBusinessRow
            {
                Id = Guid.CreateVersion7(),
                Name = "Sharma Plumbing",
                VerificationStatus = "UNVERIFIED",
                OperationalStatus = "ACTIVE",
            },
            [new BusinessCategoryRow { CategoryId = Plumbing, IsPrimary = true }],
            [
                new BranchSummaryRow { Id = openBranch, Name = "Indiranagar", LocationType = "STOREFRONT",
                    LocalityId = LocalityIds[0] },
                new BranchSummaryRow { Id = unknownHours, Name = "Mobile", LocationType = "SERVICE_AREA_ONLY" },
            ],
            [Hours(openBranch, 1, TimeSpan.FromHours(9), TimeSpan.FromHours(18))],
            [Special(unknownHours, "2026-12-14", "CLOSED")]);

        var business = ProfileBuilder.Business(rows, Vocabulary, "kn", Now);

        Assert.False(business.IsVerifiedProvider);
        Assert.Equal([new PublicCategory(Plumbing, "Plumbing", "ಪ್ಲಂಬಿಂಗ್")], business.Categories);
        Assert.Equal([new PublicBranchSummary(openBranch, "Indiranagar", "STOREFRONT", "ಇಂದಿರಾನಗರ", true),
            new PublicBranchSummary(unknownHours, "Mobile", "SERVICE_AREA_ONLY", null, null)], business.Branches);

        var closedBusiness = rows with { Business = rows.Business with { OperationalStatus = "TEMPORARILY_CLOSED" } };
        Assert.All(ProfileBuilder.Business(closedBusiness, Vocabulary, "en", Now).Branches,
            branch => Assert.False(branch.OpenNow));
    }

    internal static BranchProfileRows Rows(PublicBranchRow branch) => new(branch, [], [], [], null, [], true);

    internal static PublicBranchRow Branch(string locationType)
    {
        var isServiceAreaOnly = locationType == "SERVICE_AREA_ONLY";
        return new PublicBranchRow
        {
            BranchId = Guid.CreateVersion7(),
            BusinessId = Guid.CreateVersion7(),
            Name = "Sharma Plumbing",
            BusinessName = "Sharma Plumbing",
            Slug = "sharma-plumbing",
            LocationType = locationType,
            Lat = isServiceAreaOnly ? null : 12.97,
            Lon = isServiceAreaOnly ? null : 77.64,
            PublicAddressText = isServiceAreaOnly ? null : "12 CMH Road",
            VerificationStatus = "VERIFIED",
            VerifiedAt = Utc(-1000),
            OperationalStatus = "ACTIVE",
            ManagementStatus = "MANAGED",
            UpdatedAt = Utc(-100),
        };
    }

    private static WeeklyHoursRow Hours(Guid branchId, int day, TimeSpan opensAt, TimeSpan closesAt) => new()
    {
        BranchId = branchId,
        ScheduleKind = "OPENING",
        DayOfWeek = day,
        OpensAt = opensAt,
        ClosesAt = closesAt,
        UpdatedAt = Utc(-200),
    };

    private static SpecialHoursRow Special(Guid branchId, string date, string kind, TimeSpan? opensAt = null,
        TimeSpan? closesAt = null) => new()
        {
            BranchId = branchId,
            DateFrom = DateOnly.Parse(date, CultureInfo.InvariantCulture),
            DateTo = DateOnly.Parse(date, CultureInfo.InvariantCulture),
            Kind = kind,
            OpensAt = opensAt,
            ClosesAt = closesAt,
            Note = kind == "CLOSED" ? null : "Christmas",
            UpdatedAt = Utc(-200),
        };

    /// <summary>A database timestamp (UTC) this many minutes from now.</summary>
    private static DateTime Utc(int minutes) => Now.AddMinutes(minutes).UtcDateTime;

    private static VocabularyCategory Category(Guid id, string nameEn, string nameKn) =>
        new(id, "SERVICE", nameEn, nameKn, [], null,
            new CategoryFreshness(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90)));

    private static VocabularyLocality Locality(Guid id, string nameEn, string? nameKn) =>
        new(id, nameEn, nameKn, [], 12.97, 77.64, IsPriorityNeighborhood: false, BreadthRank: 0);
}
