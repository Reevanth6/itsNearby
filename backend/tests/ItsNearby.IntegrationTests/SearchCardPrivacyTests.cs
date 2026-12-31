using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.JsonScan;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040 slice 2, security review S-5 and S-6: search cards hydrated from the Provider module (07 SR-2 step 4). The
/// branches are slice 1's profile seed: public and non-public phones, an email, a live-status note holding a phone,
/// a home-based provider, and a suspended branch whose document is still indexed. No answer holds a location for the
/// service area (LOC-05.1), a contact, a private field, or any trace of the suspended branch; a card's field names
/// are an allowlist.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchCardPrivacyTests(PostgresFixture database) : SearchApiTestBase(database), IAsyncLifetime
{
    private static readonly string[] LocationKeys =
        ["lat", "lon", "addressText", "distance", "distanceKm", "pincode", "coverage", "centerGeneralized"];

    private static readonly string[] PrivateKeys =
    [
        "pincode", "legalName", "createdBy", "setBy", "note", "suspensionReason", "websiteUrl", "privateAddressId",
        "phone", "primaryPhone", "contacts", "email",
    ];

    /// <summary>A pincode, the legal name, the suspension reason, the website and the note's start.</summary>
    private static readonly string[] PrivateValues =
        ["560034", "560095", "Ramesh Kumar Sharma", "Fraud check", "https://sharma.example", "Call "];

    /// <summary>
    /// The card fields 03 §4.7, slice 2, ST-041, ST-042 (slug), ST-051 (isLocationApproximate), ST-066 (offerSlug),
    /// ST-112 (rental), BUG-035 (hasPhone) and DEC-114 (group) allow; any other name fails.
    /// </summary>
    private static readonly string[] CardFields =
    [
        "availabilityConfirmed", "branchId", "brand", "businessId", "catalogItemId", "categories", "contactAccess",
        "coversYourArea", "directionsAvailable", "disclaimer", "distanceKm", "group", "hasPhone",
        "isLocationApproximate", "isSponsored",
        "isVerifiedProvider", "liveStatus", "localityName", "locationType", "managementStatus", "model", "name",
        "offerId", "offerSlug", "openNow", "operationalStatus", "price", "primaryPhone", "rating", "rental",
        "resultKind", "slug", "source", "stock", "title", "todayHours",
    ];

    public async Task InitializeAsync()
    {
        await WriteAsync(Database.DataSource);
        var storefrontOffer = OfferAt(1, "Kitchen tap repair", Plumbing) with
        {
            BranchId = Guid.Parse(Storefront),
            BusinessId = Guid.Parse(MainBusiness)
        };
        var homeVisits = BranchAt(0, "Sharma Plumbing Home Visits", Plumbing) with
        {
            Id = Guid.Parse(ServiceAreaOnly),
            BranchId = Guid.Parse(ServiceAreaOnly),
            BusinessId = Guid.Parse(MainBusiness),
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(Origin, 6)
        };
        var closedOffer = OfferAt(2, "Bathroom tap repair", Plumbing) with
        {
            BranchId = Guid.Parse(BranchOfClosed),
            BusinessId = Guid.Parse(ClosedBusiness)
        };
        var suspendedOffer = OfferAt(3, "Leaking tap repair", Plumbing) with
        {
            BranchId = Guid.Parse(BranchOfSuspended),
            BusinessId = Guid.Parse(SuspendedBusiness)
        };
        await SeedAsync([storefrontOffer, closedOffer, suspendedOffer], [homeVisits], seedsBranches: false);
    }

    public Task DisposeAsync() => DeleteAsync(Database.DataSource);

    [Fact]
    public async Task A_service_area_providers_card_holds_no_location()
    {
        // LOC-05.1: hydration adds no point, address or distance; the card says only that it covers the area.
        var card = (await CardsAsync())
            .Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(ServiceAreaOnly));

        Assert.Empty(KeysOf(card).Intersect(LocationKeys));
        Assert.True(card.GetProperty("coversYourArea").GetBoolean());
    }

    [Fact]
    public async Task No_card_holds_a_contact_or_a_private_field()
    {
        // API-21.0 until ST-041, ARC-02.5: the seeded branches have phones, an email and a note holding a phone.
        var answer = await AnswerAsync();

        Assert.Empty(KeysOf(answer).Intersect(PrivateKeys));
        var values = StringValuesOf(answer).ToList();
        Assert.DoesNotContain(values, value => HoldsAPhone(value) || value.Contains('@'));
        Assert.DoesNotContain(values, value => ContactValues.Any(value.Contains));
        Assert.DoesNotContain(values, value => PrivateValues.Any(value.Contains));
    }

    [Fact]
    public async Task A_cards_fields_are_the_allowlisted_ones()
    {
        await using var host = new AuthTestHost(Database, settings: UnhurriedSearch.Settings());
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        var guestCards = await CardsAsync();
        var signedInCards = ResultsOf(await SignedInAnswerAsync(host, token));

        var names = guestCards.Concat(signedInCards)
            .SelectMany(card => card.EnumerateObject().Select(field => field.Name)).Distinct().ToList();

        Assert.Empty(names.Except(CardFields));
    }

    [Fact]
    public async Task A_guests_cards_ask_for_sign_in_and_offer_no_directions()
    {
        // ADR-12, API-21.0 (ST-041).
        var cards = await CardsAsync();

        Assert.All(cards, card => Assert.Equal(("SIGN_IN_REQUIRED", false),
            (card.GetProperty("contactAccess").GetString(), card.GetProperty("directionsAvailable").GetBoolean())));
        Assert.All(cards, card => Assert.False(card.TryGetProperty("primaryPhone", out _)));
        // BUG-035: the storefront has a number to sign in for; the service-area provider's only contact is WhatsApp.
        Assert.Equal([(Guid.Parse(Storefront), true), (Guid.Parse(ServiceAreaOnly), false)],
            cards.Where(card => card.GetProperty("branchId").GetGuid() != Guid.Parse(BranchOfClosed))
                .Select(card => (card.GetProperty("branchId").GetGuid(), card.GetProperty("hasPhone").GetBoolean()))
                .Distinct().OrderByDescending(card => card.Item2));
    }

    [Fact]
    public async Task A_private_number_is_no_number_to_sign_in_for()
    {
        // BUG-035: a guest's card says "has a phone" only of one that signing in would show.
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE provider.branch_contacts SET is_public = false WHERE branch_id = @id::uuid AND kind = 'PHONE'
                """, new { id = Storefront });

        Assert.All((await CardsAsync()).Where(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(Storefront)),
            card => Assert.False(card.GetProperty("hasPhone").GetBoolean()));
    }

    [Fact]
    public async Task A_second_number_is_offered_by_the_profile_which_shows_it_and_not_by_the_card()
    {
        // BUG-035: each offers what signing in would show there. The main number is private, the other one public.
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE provider.branch_contacts SET is_public = NOT is_primary
                WHERE branch_id = @id::uuid AND kind = 'PHONE'
                """, new { id = Storefront });
        await using var host = new AuthTestHost(Database);
        var cards = host.Services.GetRequiredService<IBranchCardSource>();

        var card = (await cards.ReadAsync(new BranchCardRequest([Guid.Parse(Storefront)], "en", Now),
            CancellationToken.None))[Guid.Parse(Storefront)];
        var profile = await AuthTestHost.ReadJsonAsync(await host.Client.GetAsync($"/v1/branches/{Storefront}"));

        Assert.Equal((false, true), (card.HasPhone, profile.GetProperty("hasPhone").GetBoolean()));
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "+919876543210")]
    public async Task The_card_read_gives_the_number_itself_only_when_it_is_asked_for(bool isAsked, string? number)
    {
        // API-21.0, BUG-035: for a guest the number doesn't leave the database, only that there is one.
        await using var host = new AuthTestHost(Database);
        var cards = host.Services.GetRequiredService<IBranchCardSource>();

        var card = (await cards.ReadAsync(new BranchCardRequest([Guid.Parse(Storefront)], "en", Now, isAsked),
            CancellationToken.None))[Guid.Parse(Storefront)];

        Assert.Equal((true, number), (card.HasPhone, card.PrimaryPhone));
    }

    [Fact]
    public async Task A_signed_in_callers_cards_carry_the_public_primary_phone_and_directions_to_a_storefront()
    {
        // ADR-12, API-21.0, LOC-05 (ST-041): the storefront's public primary phone; the service-area provider's only
        // contact is WhatsApp, so no phone, and no Directions; the private phone nowhere.
        await using var host = new AuthTestHost(Database, settings: UnhurriedSearch.Settings());
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        var answer = await SignedInAnswerAsync(host, token);
        var cards = ResultsOf(answer);
        JsonElement CardOf(string branchId) =>
            cards.Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(branchId));

        Assert.Equal(("AVAILABLE", "+919876543210", true), (CardOf(Storefront).GetProperty("contactAccess").GetString(),
            CardOf(Storefront).GetProperty("primaryPhone").GetString(),
            CardOf(Storefront).GetProperty("directionsAvailable").GetBoolean()));
        Assert.Equal(("AVAILABLE", false), (CardOf(ServiceAreaOnly).GetProperty("contactAccess").GetString(),
            CardOf(ServiceAreaOnly).GetProperty("directionsAvailable").GetBoolean()));
        Assert.False(CardOf(ServiceAreaOnly).TryGetProperty("primaryPhone", out _));
        Assert.Equal((true, false), (CardOf(Storefront).GetProperty("hasPhone").GetBoolean(),
            CardOf(ServiceAreaOnly).GetProperty("hasPhone").GetBoolean()));
        Assert.DoesNotContain(StringValuesOf(answer), value => value.Contains("+919812345678"));
    }

    [Fact]
    public async Task A_signed_in_user_without_the_required_consents_gets_the_guests_cards()
    {
        // DEC-006: search is open to guests, so the gate is checked before any phone is read.
        await using var host = new AuthTestHost(Database, settings: UnhurriedSearch.Settings());
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));

        var answer = await SignedInAnswerAsync(host, token);

        Assert.DoesNotContain(StringValuesOf(answer), value => ContactValues.Any(value.Contains));
        Assert.All(ResultsOf(answer), card => Assert.Equal("SIGN_IN_REQUIRED",
            card.GetProperty("contactAccess").GetString()));
    }

    [Fact]
    public async Task A_branch_suspended_after_it_was_indexed_leaves_no_trace()
    {
        // S-6: its document is still indexed (the event that would delete it comes with ST-050); hydration doesn't
        // find it, so no card, name or id of it is anywhere in the answer.
        var answer = await AnswerAsync();
        var text = answer.GetRawText();

        Assert.DoesNotContain(BranchOfSuspended, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SuspendedBusiness, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Suspended", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Leaking tap repair", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_card_shows_its_branchs_name_locality_hours_and_live_status_from_the_profile()
    {
        // 07 SR-2 step 4, 03 §4.7: the offer card's name is its branch's; a closed business shows no live status.
        // On the seed's own day, whatever today is: the storefront has a holiday (25 December), and may get others.
        var clock = new TestClock();
        clock.Advance(Now - clock.UtcNow);
        await using var api = new DatabaseApiFactory(Database.ConnectionString, UnhurriedSearch.Settings(),
            new TestHostOverrides(Clock: clock));
        var cards = ResultsOf(await SearchAsync(api.CreateClient(), Near("tap repair")));
        var storefront = cards.Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(Storefront));
        var closed = cards.Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(BranchOfClosed));

        Assert.Equal(("Sharma Plumbing Koramangala", "Koramangala"),
            (storefront.GetProperty("name").GetString(), storefront.GetProperty("localityName").GetString()));
        // ST-042: the profile's slug, so the card links to /b/{slug}-{branchId} without a redirect.
        Assert.Equal(("st040-sharma-plumbing", "st040-closed"),
            (storefront.GetProperty("slug").GetString(), closed.GetProperty("slug").GetString()));
        Assert.Equal("09:00", storefront.GetProperty("todayHours")[0].GetProperty("opensAt").GetString());
        Assert.Equal("AVAILABLE", storefront.GetProperty("liveStatus").GetProperty("status").GetString());
        Assert.Equal(("TEMPORARILY_CLOSED", false), (closed.GetProperty("operationalStatus").GetString(),
            closed.GetProperty("openNow").GetBoolean()));
        Assert.False(closed.TryGetProperty("liveStatus", out _));
    }

    [Fact]
    public async Task A_card_from_a_geocoded_address_says_its_distance_is_approximate_and_others_dont()
    {
        // 01 §4.4, ST-051 UX §12: "~" beside the distance; a service-area card has no distance, so no flag either.
        await ExecuteAsync(
            "UPDATE provider.branches SET location_source = 'GEOCODED_ADDRESS' WHERE id = @Storefront::uuid",
            new { Storefront });

        var cards = await CardsAsync();
        JsonElement CardOf(string branchId) =>
            cards.Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(branchId));

        Assert.True(CardOf(Storefront).GetProperty("isLocationApproximate").GetBoolean());
        Assert.False(CardOf(BranchOfClosed).GetProperty("isLocationApproximate").GetBoolean());
        Assert.False(CardOf(ServiceAreaOnly).TryGetProperty("isLocationApproximate", out _));
    }

    [Fact]
    public async Task A_card_in_kannada_names_the_branch_in_kannada_and_falls_back_to_english()
    {
        // NFR-11: the name in the request's language; a branch with no Kannada name keeps its English one, and since
        // it holds its business's English name, the business isn't named again in Kannada (design §21).
        var cards = ResultsOf(await AnswerAsync("&lang=kn"));
        string? NameOf(string branchId) => cards
            .Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(branchId))
            .GetProperty("name").GetString();

        Assert.Equal("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ", NameOf(Storefront));
        Assert.Equal("Sharma Plumbing Home Visits", NameOf(ServiceAreaOnly));
    }

    private async Task<JsonElement> AnswerAsync(string extra = "")
    {
        await using var api = Api();
        return await SearchAsync(api.CreateClient(), Near("tap repair", extra));
    }

    private async Task<List<JsonElement>> CardsAsync() => ResultsOf(await AnswerAsync());

    private static async Task<JsonElement> SignedInAnswerAsync(AuthTestHost host, string token)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, Near("tap repair"), token);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }
}
