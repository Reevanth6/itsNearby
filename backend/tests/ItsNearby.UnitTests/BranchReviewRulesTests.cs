using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 5: the rules of a staff decision on a flagged branch (design §26.4, §31; architect F1, F6; security
/// S-16, S-17), and the staff lists' items (design §26.3).
/// </summary>
public sealed class BranchReviewRulesTests
{
    private static readonly Guid BranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid OtherBranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly Guid BusinessId = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid OtherBusinessId = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid Actor = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly string TenCharacters = new('x', 10);

    private static readonly BranchRow Branch = new()
    {
        Id = BranchId,
        BusinessId = BusinessId,
        Name = "Meera Tailoring",
        LocationType = LocationTypes.Storefront,
        Status = BranchStatuses.Draft,
        LocationReviewReason = LocationReviewReasons.GpsUnchecked
    };

    public static TheoryData<string?, string?, string?, string> InvalidLocationDecisions => new()
    {
        { null, "LOCATION_CONFIRMED", null, "decision must be one of CLEAR, REJECT." },
        { "APPROVE", "LOCATION_CONFIRMED", null, "decision must be one of CLEAR, REJECT." },
        { "CLEAR", null, null, "reasonCode must be one of LOCATION_CONFIRMED, OWNER_CONFIRMED for CLEAR." },
        // A reason code of the other decision is refused: OTHER is a reason to reject, never to accept.
        { "CLEAR", "OTHER", TenCharacters, "reasonCode must be one of LOCATION_CONFIRMED, OWNER_CONFIRMED for CLEAR." },
        {
            "REJECT", "LOCATION_CONFIRMED", TenCharacters,
            "reasonCode must be one of LOCATION_NOT_CONFIRMED, OTHER, SUSPECTED_TAKEOVER for REJECT."
        },
        { "REJECT", "SUSPECTED_TAKEOVER", null, "note must say why, in at least 10 characters." },
        // Spaces don't count: the note is trimmed before it is measured.
        { "REJECT", "SUSPECTED_TAKEOVER", "   123456789   ", "note must say why, in at least 10 characters." },
        { "CLEAR", "OWNER_CONFIRMED", new string('x', 501), "note must be at most 500 characters." },
        { "REJECT", "OTHER", new string('x', 501), "note must be at most 500 characters." },
    };

    [Theory]
    [MemberData(nameof(InvalidLocationDecisions))]
    public void A_location_decision_names_a_decision_its_own_reason_and_a_note_where_one_is_needed(string? decision,
        string? reasonCode, string? note, string message)
    {
        var problem = BranchReviewDecisions.ProblemOf(new BranchReviewDecisionRequest(decision, reasonCode, note),
            BranchReviewDecisions.LocationReasons);

        Assert.Equal(("validation_failed", 400, message), (problem?.Code, problem?.Status, problem?.Message));
    }

    public static TheoryData<string, string, string?> ValidLocationDecisions => new()
    {
        { "CLEAR", "LOCATION_CONFIRMED", null },
        { "CLEAR", "OWNER_CONFIRMED", "" },
        { "CLEAR", "OWNER_CONFIRMED", new string('x', 500) },
        // An optional note may be short.
        { "CLEAR", "LOCATION_CONFIRMED", "ok" },
        { "REJECT", "LOCATION_NOT_CONFIRMED", TenCharacters },
        { "REJECT", "OTHER", $"  {TenCharacters}  " },
    };

    [Theory]
    [MemberData(nameof(ValidLocationDecisions))]
    public void A_complete_location_decision_passes(string decision, string reasonCode, string? note)
    {
        Assert.Null(BranchReviewDecisions.ProblemOf(new BranchReviewDecisionRequest(decision, reasonCode, note),
            BranchReviewDecisions.LocationReasons));
    }

    [Fact]
    public void A_phone_flag_is_only_marked_as_checked()
    {
        // DEC-053 item 1.
        var reasons = BranchReviewDecisions.ContactReasons;

        Assert.Null(BranchReviewDecisions.ProblemOf(new("CLEAR", "PHONES_CONFIRMED", null), reasons));
        Assert.Equal("decision must be one of CLEAR.",
            BranchReviewDecisions.ProblemOf(new("REJECT", "OTHER", TenCharacters), reasons)?.Message);
        Assert.Equal("reasonCode must be one of PHONES_CONFIRMED for CLEAR.",
            BranchReviewDecisions.ProblemOf(new("CLEAR", "LOCATION_CONFIRMED", null), reasons)?.Message);
    }

    [Theory]
    // A waiting point: CLEAR takes it, REJECT drops it, whatever the status (architect F1).
    [InlineData("CLEAR", BranchStatuses.Published, true, LocationDecisionWrite.TakePending)]
    [InlineData("CLEAR", BranchStatuses.Hidden, true, LocationDecisionWrite.TakePending)]
    [InlineData("CLEAR", BranchStatuses.Draft, true, LocationDecisionWrite.TakePending)]
    [InlineData("REJECT", BranchStatuses.Published, true, LocationDecisionWrite.DropFlag)]
    [InlineData("REJECT", BranchStatuses.Draft, true, LocationDecisionWrite.DropFlag)]
    // A draft's flagged point is its public one: CLEAR keeps it, REJECT removes it.
    [InlineData("CLEAR", BranchStatuses.Draft, false, LocationDecisionWrite.DropFlag)]
    [InlineData("REJECT", BranchStatuses.Draft, false, LocationDecisionWrite.RemoveDraftPoint)]
    // A row flagged before slice 5 past DRAFT with nothing waiting never loses its public point (ck_point_by_type).
    [InlineData("REJECT", BranchStatuses.Hidden, false, LocationDecisionWrite.DropFlag)]
    [InlineData("CLEAR", BranchStatuses.Suspended, false, LocationDecisionWrite.DropFlag)]
    public void A_location_decision_acts_on_whether_a_point_waits(string decision, string status, bool isWaiting,
        LocationDecisionWrite expected)
    {
        var branch = Branch with { Status = status, PendingLat = isWaiting ? 12.95 : null };

        Assert.Equal(expected, BranchReviewDecisions.WriteOf(decision, branch));
    }

    [Fact]
    public void A_changes_author_is_named_by_the_role_they_hold_now()
    {
        // Security S-17: OWNER of the business, BRANCH_MANAGER of this branch, else NONE.
        ProviderRoleHolding[] holdings =
        [
            new(Actor, BusinessId, ProviderRoleNames.CatalogEditor, null),
            new(Actor, BusinessId, ProviderRoleNames.BranchManager, OtherBranchId),
            new(Actor, OtherBusinessId, ProviderRoleNames.Owner, null),
        ];

        Assert.Equal("NONE", ActorRoles.Of(holdings, Actor, BusinessId, BranchId));
        Assert.Equal("NONE", ActorRoles.Of(holdings, null, BusinessId, BranchId));
        Assert.Equal("NONE", ActorRoles.Of(holdings, Guid.NewGuid(), OtherBusinessId, BranchId));
        Assert.Equal("BRANCH_MANAGER", ActorRoles.Of(holdings, Actor, BusinessId, OtherBranchId));
        Assert.Equal("OWNER", ActorRoles.Of(holdings, Actor, OtherBusinessId, BranchId));
        Assert.Equal("OWNER", ActorRoles.Of([.. holdings, new(Actor, BusinessId, ProviderRoleNames.Owner, null)],
            Actor, BusinessId, OtherBranchId));
    }

    [Fact]
    public void A_cursor_names_the_last_rows_flag_time_and_branch()
    {
        var flaggedSince = new DateTimeOffset(2026, 12, 18, 6, 30, 0, TimeSpan.FromHours(5.5));

        var cursor = FlagCursor.Of(flaggedSince, BranchId);

        Assert.Equal($"{flaggedSince.UtcTicks}_{BranchId}", cursor);
        Assert.True(FlagCursor.TryRead(cursor, out var after));
        Assert.Equal((flaggedSince, BranchId), after);
        Assert.Equal(TimeSpan.Zero, after!.Value.FlaggedSince.Offset);
        Assert.True(FlagCursor.TryRead(null, out var first));
        Assert.Null(first);
    }

    [Theory]
    [InlineData("")]
    [InlineData("638700000000000000")]
    [InlineData("638700000000000000_not-a-guid")]
    [InlineData("-1_00000000-0000-0000-0000-0000000000c1")]
    [InlineData("x_00000000-0000-0000-0000-0000000000c1")]
    [InlineData("1_2_00000000-0000-0000-0000-0000000000c1")]
    [InlineData("3155378976000000000_00000000-0000-0000-0000-0000000000c1")]
    public void A_cursor_the_server_didnt_make_is_refused(string cursor)
    {
        Assert.False(FlagCursor.TryRead(cursor, out var after));
        Assert.Null(after);
        Assert.Equal(("invalid_cursor", 400), (FlagCursor.Invalid.Code, FlagCursor.Invalid.Status));
    }

    private static LocationReviewRow LocationRow => new()
    {
        BranchId = BranchId,
        BranchName = "Meera Tailoring",
        BusinessId = BusinessId,
        BusinessName = "Meera Tailoring Works",
        Status = BranchStatuses.Published,
        LocationType = LocationTypes.Storefront,
        Version = 7,
        Reason = LocationReviewReasons.MovedFar,
        FlaggedSince = new DateTime(2026, 12, 18, 1, 0, 0, DateTimeKind.Unspecified),
        ChangesIn30Days = 2,
        PublicLat = 12.9355,
        PublicLon = 77.6248,
        PublicAddressText = "12, 80 Feet Road",
        PublicLocalityName = "Koramangala",
        PublicPincode = "560034",
        PublicSource = LocationSources.OwnerGps,
        PublicAccuracyM = 15,
        PendingLat = 12.9535,
        PendingLon = 77.6248,
        PendingAddressText = "1, 100 Feet Road",
        PendingLocalityName = "Indiranagar",
        PendingPincode = "560038",
        PendingSource = LocationSources.GeocodedAddress,
        DistanceMetres = 2001
    };

    [Fact]
    public void A_waiting_point_is_shown_beside_the_public_one()
    {
        var change = new LocationChangeDto(DateTimeOffset.UnixEpoch, LocationSources.OwnerGps, 2001,
            LocationReviewReasons.MovedFar, ActorRoles.Owner);

        var item = LocationRow.ToDto([change]);

        Assert.Equal(new ReviewPointDto(12.9355, 77.6248, "12, 80 Feet Road", "Koramangala", "560034",
            LocationSources.OwnerGps, 15), item.Current);
        Assert.Equal(new ReviewPointDto(12.9535, 77.6248, "1, 100 Feet Road", "Indiranagar", "560038",
            LocationSources.GeocodedAddress, null), item.Proposed);
        Assert.Equal((BranchId, "Meera Tailoring", BusinessId, "Meera Tailoring Works", "PUBLISHED", "STOREFRONT", 7),
            (item.BranchId, item.BranchName, item.BusinessId, item.BusinessName, item.Status, item.LocationType,
                item.Version));
        Assert.Equal(("MOVED_FAR", new DateTimeOffset(2026, 12, 18, 1, 0, 0, TimeSpan.Zero), 2001, 2),
            (item.Reason, item.FlaggedSince, item.DistanceMetres, item.ChangesIn30Days));
        Assert.Equal([change], item.RecentChanges);
    }

    [Fact]
    public void A_drafts_flagged_point_is_the_proposal_with_nothing_current()
    {
        // Design §26.3: a draft stores its flagged point as its public one; nothing public came before it.
        var draft = LocationRow with
        {
            Status = BranchStatuses.Draft,
            PendingLat = null,
            PendingLon = null,
            DistanceMetres = null
        };

        var item = draft.ToDto([]);

        Assert.Null(item.Current);
        Assert.Equal(new ReviewPointDto(12.9355, 77.6248, "12, 80 Feet Road", "Koramangala", "560034",
            LocationSources.OwnerGps, 15), item.Proposed);
        // Half a point is no point (a latitude without its longitude, either way round).
        Assert.Null((draft with { PublicLon = null }).ToDto([]).Proposed);
        Assert.Null((draft with { PublicLat = null }).ToDto([]).Proposed);
        Assert.Null((LocationRow with { PendingLon = null }).ToDto([]).Current);
    }

    [Fact]
    public void A_phone_item_and_the_changes_carry_utc_times_and_roles_not_ids()
    {
        var since = new DateTime(2026, 12, 18, 1, 0, 0, DateTimeKind.Unspecified);
        var row = new ContactReviewRow
        {
            BranchId = BranchId,
            BranchName = "Ravi Plumbing",
            BusinessId = BusinessId,
            BusinessName = "Ravi Plumbing and Sanitary",
            Status = BranchStatuses.Published,
            LocationType = LocationTypes.ServiceAreaOnly,
            Version = 4,
            Reason = ContactReviewReasons.PhoneChangeLimit,
            FlaggedSince = since,
            ChangesIn30Days = 4
        };
        var phoneChange = new ContactChangeRow
        {
            BranchId = BranchId, OccurredAt = since, PreviousPhones = ["+919876543210"], ActorUserId = Actor
        }.ToDto(ActorRoles.None);
        var locationChange = new LocationChangeRow(BranchId, since, LocationSources.OwnerGps, null, null, null)
            .ToDto(ActorRoles.BranchManager);

        var item = row.ToDto(["+919876543211"], [phoneChange]);

        var utc = new DateTimeOffset(2026, 12, 18, 1, 0, 0, TimeSpan.Zero);
        Assert.Equal(new ContactReviewItemDto(BranchId, "Ravi Plumbing", BusinessId, "Ravi Plumbing and Sanitary",
            "PUBLISHED", "SERVICE_AREA_ONLY", 4, "PHONE_CHANGE_LIMIT", utc, item.Phones, 4, item.RecentChanges), item);
        Assert.Equal(["+919876543211"], item.Phones);
        Assert.Equal((utc, "NONE"), (phoneChange.OccurredAt, phoneChange.ActorRole));
        Assert.Equal(["+919876543210"], phoneChange.PreviousPhones);
        Assert.Equal(new LocationChangeDto(utc, "OWNER_GPS", null, null, "BRANCH_MANAGER"), locationChange);
    }

    [Fact]
    public void Every_refusal_says_what_staff_can_do()
    {
        Assert.Equal(("not_found", 404), (BranchReviewErrors.NotFlagged.Code, BranchReviewErrors.NotFlagged.Status));
        Assert.Equal(("conflict_of_interest", 403),
            (BranchReviewErrors.ConflictOfInterest.Code, BranchReviewErrors.ConflictOfInterest.Status));
        Assert.Equal(("coverage_outside_service_region", 422),
            (BranchReviewErrors.ProposedLocationUnusable.Code, BranchReviewErrors.ProposedLocationUnusable.Status));
    }
}
