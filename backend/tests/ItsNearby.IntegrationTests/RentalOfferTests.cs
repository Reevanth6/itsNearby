using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-110 (RENT-01, RENT-02; design Docs/design/ST-110-rental-offers.md): an offer in a rental category through the
/// API, from the seeded categories (migration 0070) to a guest's page.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RentalOfferTests(PostgresFixture database) : PublicOfferTestBase(database)
{
    private async Task<Dictionary<string, object?>> ScooterAsync(Guid branchId) => new()
        {
            ["branchId"] = branchId,
            ["newItem"] = new Dictionary<string, object?>
            {
                ["categoryId"] = await CategoryAsync("self-drive-rentals"), ["kind"] = "SERVICE",
                ["name"] = "Honda Activa 6G"
            },
            ["priceType"] = "FIXED",
            ["priceAmount"] = 400,
            ["priceUnit"] = "day",
            ["priceUnitKn"] = "ದಿನ",
            ["attributes"] = new Dictionary<string, object?>
            {
                ["rental_min"] = 2,
                ["rental_min_period"] = "DAY",
                ["rental_deposit"] = "₹2,000, returned the same day",
                ["rental_driving_licence"] = true,
                ["rental_id_proof"] = true,
                ["rental_bring"] = "Original licence, not a photo"
            }
        };

    [Theory]
    [InlineData("self-drive-rentals")]
    [InlineData("furniture-appliance-rental")]
    [InlineData("costume-ethnic-wear-rental")]
    [InlineData("event-equipment-rental")]
    public async Task Each_rental_category_defines_the_terms_and_takes_a_fixed_or_a_starting_rent(string slug)
    {
        await using var host = Host();

        var category = await GuestJsonAsync(host, $"/v1/categories/{await CategoryAsync(slug)}");

        Assert.Equal(["rental_address_proof", "rental_bring", "rental_deposit", "rental_driving_licence",
            "rental_id_proof", "rental_min", "rental_min_period"],
            category.GetProperty("attributes").EnumerateArray().Select(item => item.GetProperty("key").GetString()));
        Assert.Equal(["FIXED", "STARTING_AT"], category.GetProperty("profile").GetProperty("allowedPriceTypes")
            .EnumerateArray().Select(type => type.GetString()));
    }

    [Fact]
    public async Task A_guest_reads_the_rent_and_the_terms_as_the_owner_wrote_them()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var body = await ScooterAsync(branch.BranchId);
        body["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);

        var shown = await GuestJsonAsync(host, $"/v1/offers/{offer.GetProperty("id").GetGuid()}");

        var price = shown.GetProperty("price");
        Assert.Equal(("FIXED", 400m, "day"), (price.GetProperty("type").GetString(),
            price.GetProperty("amount").GetDecimal(), price.GetProperty("unit").GetString()));
        var terms = shown.GetProperty("attributes");
        Assert.Equal((2m, "DAY", "₹2,000, returned the same day", "Original licence, not a photo"),
            (terms.GetProperty("rental_min").GetDecimal(), terms.GetProperty("rental_min_period").GetString(),
                terms.GetProperty("rental_deposit").GetString(), terms.GetProperty("rental_bring").GetString()));
        Assert.True(terms.GetProperty("rental_driving_licence").GetBoolean());
        Assert.False(terms.TryGetProperty("rental_address_proof", out _));
    }

    [Fact]
    public async Task A_rent_without_a_period_and_a_shortest_rental_without_one_are_refused_by_field()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await ScooterAsync(branch.BranchId);
        body["priceUnit"] = "night";
        body["attributes"] = new Dictionary<string, object?> { ["rental_min"] = 2 };

        var errors = await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, body));

        Assert.Equal(new Dictionary<string, string>
        {
            ["priceUnit"] = "invalid", ["attributes.rental_min_period"] = "required"
        }, errors);
    }

    [Theory]
    [InlineData("HOURLY", 400)]
    [InlineData("QUOTE", null)]
    public async Task A_rent_is_always_an_amount_for_a_period(string priceType, int? amount)
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await ScooterAsync(branch.BranchId);
        body["priceType"] = priceType;
        body["priceAmount"] = amount;
        body["priceUnit"] = null;
        body["priceUnitKn"] = null;

        await AssertProblemAsync(await CreateAsync(host, branch.Creator.Token, body),
            HttpStatusCode.UnprocessableEntity, "price_type_not_allowed");
    }

    [Theory]
    [InlineData("rental_deposit", "Call 98765 43210 for the deposit", "contact_details_not_allowed")]
    [InlineData("rental_bring", "See www.example.com/papers", "link_not_allowed")]
    public async Task The_terms_hold_no_phone_number_and_no_link(string key, string text, string code)
    {
        // Security review ST-110 T-2: a deposit note is public text; ADR-12 keeps numbers behind a sign-in.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await ScooterAsync(branch.BranchId);
        body["attributes"] = new Dictionary<string, object?> { [key] = text };

        var errors = await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, body));

        Assert.Equal(new Dictionary<string, string> { [$"attributes.{key}"] = code }, errors);
    }

    [Fact]
    public async Task Changing_the_terms_keeps_the_rent_and_changing_the_rent_keeps_the_terms()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await ScooterAsync(branch.BranchId));

        var dearer = await PatchedOfferAsync(host, branch.Creator.Token, offer,
            new { priceType = "STARTING_AT", priceAmount = 2500, priceUnit = "week", priceUnitKn = "ವಾರ" });
        var shorter = await PatchedOfferAsync(host, branch.Creator.Token, dearer, new
        {
            attributes = new Dictionary<string, object?> { ["rental_min"] = 1, ["rental_min_period"] = "WEEK" }
        });

        Assert.Equal("DAY", dearer.GetProperty("attributes").GetProperty("rental_min_period").GetString());
        var price = shorter.GetProperty("price");
        Assert.Equal(("STARTING_AT", 2500m, "week"), (price.GetProperty("type").GetString(),
            price.GetProperty("amount").GetDecimal(), price.GetProperty("unit").GetString()));
        Assert.Equal(["rental_min", "rental_min_period"], shorter.GetProperty("attributes").EnumerateObject()
            .Select(term => term.Name).Order());
    }
}
