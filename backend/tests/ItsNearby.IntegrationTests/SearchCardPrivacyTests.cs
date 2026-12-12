using System.Text.Json;
using ItsNearby.Modules.Search;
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

    /// <summary>The card fields 03 §4.7 and slice 2 allow; any other name fails.</summary>
    private static readonly string[] CardFields =
    [
        "availabilityConfirmed", "branchId", "brand", "businessId", "catalogItemId", "categories", "coversYourArea",
        "disclaimer", "distanceKm", "isSponsored", "isVerifiedProvider", "liveStatus", "localityName",
        "locationType", "managementStatus", "model", "name", "offerId", "openNow", "operationalStatus", "price",
        "rating", "resultKind", "source", "stock", "title", "todayHours",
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
        Assert.DoesNotContain(values, value => PhoneShape().IsMatch(value) || value.Contains('@'));
        Assert.DoesNotContain(values, value => ContactValues.Any(value.Contains));
        Assert.DoesNotContain(values, value => PrivateValues.Any(value.Contains));
    }

    [Fact]
    public async Task A_cards_fields_are_the_allowlisted_ones()
    {
        var names = (await CardsAsync()).SelectMany(card => card.EnumerateObject().Select(field => field.Name))
            .Distinct().ToList();

        Assert.Empty(names.Except(CardFields));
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
        var cards = await CardsAsync();
        var storefront = cards.Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(Storefront));
        var closed = cards.Single(card => card.GetProperty("branchId").GetGuid() == Guid.Parse(BranchOfClosed));

        Assert.Equal(("Sharma Plumbing Koramangala", "Koramangala"),
            (storefront.GetProperty("name").GetString(), storefront.GetProperty("localityName").GetString()));
        Assert.Equal("09:00", storefront.GetProperty("todayHours")[0].GetProperty("opensAt").GetString());
        Assert.Equal("AVAILABLE", storefront.GetProperty("liveStatus").GetProperty("status").GetString());
        Assert.Equal(("TEMPORARILY_CLOSED", false), (closed.GetProperty("operationalStatus").GetString(),
            closed.GetProperty("openNow").GetBoolean()));
        Assert.False(closed.TryGetProperty("liveStatus", out _));
    }

    [Fact]
    public async Task A_card_in_kannada_names_the_branch_in_kannada_and_falls_back_to_english()
    {
        // NFR-11: the name in the request's language; a branch with no Kannada name keeps its English one.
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
}
