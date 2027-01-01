using System.Security.Cryptography;
using System.Text;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using static ItsNearby.UnitTests.StarterTestKit;

namespace ItsNearby.UnitTests;

/// <summary>ST-083 design §9.4, rules 1 to 7 and the street: one case for each way a place stays out.</summary>
public sealed class StarterPlaceRulesTests
{
    [Fact]
    public void A_shop_becomes_a_listing_with_its_names_street_category_and_point()
    {
        var listing = Judged(("name:en", "Asha Bakery "), ("name", "ಆಶಾ ಬೇಕರಿ"), ("name:kn", "ಆಶಾ ಬೇಕರಿ"),
            ("alt_name", "Asha Cakes;Asha's"), ("name:etymology", "Asha Rao"), ("addr:housename", "Rao House"),
            ("addr:street", "80 Feet Road"), ("phone", "+919876543210"), ("website", "https://asha.example")).Listing!;

        Assert.Equal(("Asha Bakery", "ಆಶಾ ಬೇಕರಿ", "80 Feet Road"), (listing.Name, listing.NameKn, listing.Street));
        Assert.Equal((CategoryId("bakery"), Lat, Lon), (listing.CategoryId, listing.Lat, listing.Lon));
        // Whom it is named after and what its building is called are no names of the shop.
        Assert.Equal(["ashabakery", "ashacakes", "ashas", "ಆಶಾಬೇಕರಿ"],
            listing.NameKeys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_local_name_is_shown_when_the_map_has_no_English_one()
    {
        var listing = Judged(("name", "Café Ａsha")).Listing!;

        Assert.Equal("Café Asha", listing.Name); // a full-width letter is written as the plain one
        Assert.Null(listing.NameKn);
        Assert.Null(listing.Street);
    }

    [Fact]
    public void A_place_nobody_edited_since_2024_stays_out()
    {
        var limit = StarterPlaceRules.EditedSince;

        Assert.Null(StarterPlaceRules.Judge(Place() with { EditedAt = limit }, Catalog()).Rule);
        Assert.Equal(StarterRules.TooOld,
            StarterPlaceRules.Judge(Place() with { EditedAt = limit.AddSeconds(-1) }, Catalog()).Rule);
    }

    [Theory]
    [InlineData("shop", "wine")]
    [InlineData("shop", "bakery;wine")]
    [InlineData("shop", "bakery; Alcohol")]
    [InlineData("amenity", "bar")]
    [InlineData("amenity", "biergarten")]
    [InlineData("craft", "brewery")]
    [InlineData("healthcare", "clinic")]
    [InlineData("healthcare", "Skin Care")] // not a word we know: closed
    [InlineData("healthcare", "pharmacy;clinic")]
    [InlineData("office", "lawyer")]
    [InlineData("amenity", "spa;saloon;cafe")] // a value we never listed, known by its words
    [InlineData("shop", "bakery;gun_dealers")]
    [InlineData("cuisine", "coffee_shop;Hookah_Cafe")]
    [InlineData("club", "wine")]
    [InlineData("bar", "yes")]
    [InlineData("microbrewery", "yes")]
    [InlineData("hookah", "outside")]
    public void A_barred_kind_in_any_tag_keeps_the_place_out(string key, string value) =>
        Assert.Equal(StarterRules.BarredKind, Judged((key, value)).Rule);

    [Fact]
    public void A_restaurant_that_says_it_is_no_bar_comes_in() =>
        Assert.Equal(CategoryId("restaurants"),
            Judged(("shop", ""), ("amenity", "restaurant"), ("bar", "no")).Listing!.CategoryId);

    [Theory]
    [InlineData("amenity", "pharmacy", "pharmacy")]
    [InlineData("shop", "optician", "optometrist")]
    [InlineData("shop", "bakery", "no")]
    public void A_shop_that_gives_care_we_list_comes_in(string key, string value, string healthcare) =>
        Assert.NotNull(Judged(("shop", ""), (key, value), ("healthcare", healthcare)).Listing);

    [Theory]
    [InlineData("")]
    [InlineData("clothes")] // two categories of ours: we don't guess
    [InlineData("yes")]
    [InlineData(" ; ")]
    public void A_kind_that_isn_t_on_the_list_stays_out(string shop) =>
        Assert.Equal(StarterRules.NotAnAllowedKind, Judged(("shop", shop)).Rule);

    [Theory]
    [InlineData("bakery;clothes", "", "bakery")]
    [InlineData("clothes;bakery", "", "bakery")]
    [InlineData("books", "cafe", "bookstores")] // what it sells says more than what one can do there
    [InlineData("SUPERMARKET", "", "supermarket")]
    public void The_most_telling_kind_gives_the_category(string shop, string amenity, string slug) =>
        Assert.Equal(CategoryId(slug), Judged(("shop", shop), ("amenity", amenity)).Listing!.CategoryId);

    [Fact]
    public void A_category_that_is_hidden_or_closed_to_businesses_takes_no_place()
    {
        Assert.Equal(StarterRules.ClosedCategory, StarterPlaceRules.Judge(Place(), Catalog(hidden: ["bakery"])).Rule);
        Assert.Equal(StarterRules.ClosedCategory, StarterPlaceRules.Judge(Place(), Catalog(closed: ["bakery"])).Rule);
    }

    [Fact]
    public void A_bank_comes_in_though_no_business_can_enter_its_category()
    {
        var bank = Place(("shop", ""), ("amenity", "bank"), ("name", "State Bank of India"));

        Assert.Equal(CategoryId("banks-atms"), StarterPlaceRules.Judge(bank, Catalog()).Listing!.CategoryId);
        Assert.Equal(StarterRules.ClosedCategory,
            StarterPlaceRules.Judge(bank, Catalog(hidden: ["banks-atms"])).Rule);
    }

    [Theory]
    [InlineData("shop", "tailor")]
    [InlineData("shop", "bakery;tailor")] // one of its trades is enough
    [InlineData("shop", "bakery;pastry")]
    [InlineData("building", "house")]
    [InlineData("building", "Apartments")]
    [InlineData("building", "retail;house")]
    [InlineData("building", "hostel")]
    [InlineData("building:use", "residential")]
    [InlineData("tourism", "apartment")]
    [InlineData("amenity", "social_facility")]
    [InlineData("residential", "apartments")]
    [InlineData("social_facility", "group_home")]
    [InlineData("addr:flat", "3B")]
    [InlineData("addr:unit", "12")]
    [InlineData("addr:suite", "4")]
    [InlineData("addr:apartment", "4")]
    [InlineData("addr:housenumber", "Flat 3")]
    [InlineData("addr:housename", "Asha Apartments")]
    [InlineData("addr:housename", "Flat3")]
    [InlineData("addr:full", "Flat 201, Asha Homes, MG Road")]
    [InlineData("addr:street", "Flat 3, Asha Homes")]
    [InlineData("addr:place", "Asha Nilaya")]
    [InlineData("address", "Unit 3, MG Road")]
    public void A_place_that_may_be_somebody_s_home_stays_out(string key, string value) =>
        Assert.Equal(StarterRules.MaybeAHome, Judged((key, value)).Rule);

    [Theory]
    [InlineData("building", "retail")]
    [InlineData("residential", "no")]
    [InlineData("addr:floor", "1")] // a shop in a mall has one too
    [InlineData("addr:housenumber", "12/3")]
    [InlineData("addr:housename", "Flatiron House")]
    public void A_shop_in_a_building_for_shops_comes_in(string key, string value) =>
        Assert.NotNull(Judged((key, value)).Listing);

    [Theory]
    [InlineData("name", "Asha PG")]
    [InlineData("name", "Asha P.G. for Ladies")]
    [InlineData("name", "Asha Co Living")]
    [InlineData("name", "Asha Home-Stay")]
    [InlineData("alt_name", "Asha Guest House")]
    [InlineData("name", "Asha Hostel Mess")]
    [InlineData("name:kn", "ಆಶಾ ಪಿ.ಜಿ.")]
    [InlineData("name:kn", "ಆಶಾ ಹಾಸ್ಟೆಲ್")]
    [InlineData("name:kn", "ಆಶಾ ಅತಿಥಿ ಗೃಹ")]
    [InlineData("name:kn", "ಆಶಾ ವಿದ್ಯಾರ್ಥಿ ನಿಲಯ")]
    [InlineData("name:kn", "ಆಶಾ ಪೇಯಿಂಗ್ ಗೆಸ್ಟ್")]
    [InlineData("name:kn", "ಆಶಾ ಟೈಲರ್ಸ್")]
    [InlineData("name", "Asha Co-Live")]
    [InlineData("name", "Asha Stays")]
    [InlineData("name", "Asha Service Apartments")]
    [InlineData("name", "Asha PG1")]
    [InlineData("name", "Asha PG\u2122")] // a trade mark's sign, which would be written out as two letters
    [InlineData("name", "Asha Boutique")] // often run from home, as the kinds that say so
    [InlineData("name", "Asha Day Care")]
    [InlineData("old_name:kn", "ಆಶಾ ಟೈಲರ್")]
    public void A_stay_or_a_trade_from_home_is_known_by_its_name_too(string key, string value)
    {
        Assert.Equal(StarterRules.MaybeAHome, Judged((key, value)).Rule);
        Assert.Equal(StarterRules.MaybeAHome,
            Judged(("shop", ""), ("amenity", "restaurant"), (key, value)).Rule);
    }

    [Theory]
    [InlineData("Asha Ladies Wear")]
    [InlineData("Asha Residency Restaurant")]
    [InlineData("Asha Page Turner")]
    public void A_name_that_only_sounds_like_a_stay_is_no_reason(string name) =>
        Assert.Equal(name, Judged(("name", name)).Listing!.Name);

    [Theory]
    [InlineData("name", "")] // none at all
    [InlineData("name", "A")]
    [InlineData("name", "24/7")]
    [InlineData("name", "Call 98765 43210")]
    [InlineData("name", "Asha asha@example.com")]
    [InlineData("name", "asha.in")]
    [InlineData("name", "Asha\u202EBakery")]
    [InlineData("name", "Asha\nBakery")]
    [InlineData("name", "Asha Win\u0435")] // a Cyrillic letter that looks like an "e"
    [InlineData("name", "\u0391sha Bakery")] // a Greek one
    [InlineData("name", "Asha \u1C80akery")]
    [InlineData("name", "Asha Bakery \u1F00")]
    [InlineData("name", "Asha W\u0131ne")] // an "i" without its dot
    [InlineData("name", "Asha \u1D21\u026A\u0274\u1D07")] // small capitals
    [InlineData("name", "Asha W\u0585ne")] // an Armenian letter
    [InlineData("name", "Asha \U0001F171ar")] // a letter in a box
    [InlineData("name:kn", "ஆஷா")] // Tamil
    [InlineData("name:kn", "ಆ")]
    [InlineData("name:kn", "+91 98765 43210")]
    public void A_name_that_can_t_be_shown_keeps_the_place_out(string key, string value) =>
        Assert.Equal(StarterRules.UnusableName, Judged((key, value)).Rule);

    [Fact]
    public void A_name_has_the_length_a_business_may_have()
    {
        var longest = new string('a', BusinessFieldRules.MaximumNameLength);

        Assert.NotNull(Judged(("name", longest)).Listing);
        Assert.Equal(StarterRules.UnusableName, Judged(("name", longest + "a")).Rule);
    }

    [Theory]
    [InlineData("name", "Asha Wines")]
    [InlineData("name", "ASHA BAR & Restaurant")]
    [InlineData("name:kn", "ಆಶಾ ಬಾರ್")]
    [InlineData("name:kn", "ಆಶಾ ವೈನ್‌ಸ್")] // a joiner inside the word
    [InlineData("old_name", "Asha Lottery")]
    [InlineData("alt_name:en", "Bakery;Asha Clinic")]
    [InlineData("name_1", "Asha Clinic")]
    [InlineData("name", "Dr. Asha")]
    [InlineData("short_name", "Asha Notary")]
    [InlineData("name", "Asha Taproom")]
    [InlineData("name", "Asha Diagnostics")]
    [InlineData("name", "Asha Bankers")]
    [InlineData("name", "Asha Brewpub")]
    [InlineData("name", "Asha Wine\u00B2")]
    [InlineData("name", "Asha Bar2")]
    [InlineData("name", "Asha Sheesha")]
    [InlineData("name", "Asha Financial Services")]
    [InlineData("name", "Asha Hair Transplant")]
    [InlineData("name:kn", "ಆಶಾ ಬಿಯರ್")]
    [InlineData("name:kn", "ಡಾಕ್ಟರ್ ಆಶಾ")]
    [InlineData("name", "Asha W\u00EDnes")]
    [InlineData("name:kn", "ಆಶಾ ಕ್ಲಿನಿಕ್")]
    [InlineData("name:kn", "ಡಾ. ಆಶಾ")]
    public void A_barred_word_in_any_of_its_names_keeps_the_place_out(string key, string value) =>
        Assert.Equal(StarterRules.BarredWord, Judged((key, value)).Rule);

    [Theory]
    [InlineData("Barber Asha")]
    [InlineData("Asha Spare Parts")]
    [InlineData("Drishti Opticals")]
    public void A_barred_word_inside_another_word_is_no_reason(string name) =>
        Assert.Equal(name, Judged(("name", name)).Listing!.Name);

    [Theory]
    [InlineData("amenity", "bank", "Asha Small Finance Bank", null)]
    [InlineData("amenity", "bank", "Asha Chartered", null)]
    [InlineData("amenity", "bank", "Asha Gold Loan", StarterRules.BarredWord)]
    [InlineData("amenity", "bank", "Asha Credit Society", StarterRules.BarredWord)]
    [InlineData("amenity", "veterinary", "Asha Pet Hospital", null)]
    [InlineData("amenity", "veterinary", "Dr. Asha's Pet Clinic", StarterRules.BarredWord)] // names a person
    [InlineData("amenity", "bank", "ಆಶಾ ಫೈನಾನ್ಸ್ ಬ್ಯಾಂಕ್", null)]
    [InlineData("amenity", "veterinary", "ಆಶಾ ಪಶು ಆಸ್ಪತ್ರೆ", null)]
    [InlineData("amenity", "pharmacy", "ಆಶಾ ಆಸ್ಪತ್ರೆ", StarterRules.BarredWord)]
    [InlineData("amenity", "pharmacy", "Asha Hospital", StarterRules.BarredWord)]
    [InlineData("amenity", "pharmacy", "Asha Finance", StarterRules.BarredWord)]
    public void A_word_that_a_trade_s_own_name_says_is_no_reason_in_that_trade(string key, string value, string name,
        string? rule) =>
        Assert.Equal(rule, Judged(("shop", ""), (key, value), ("name", name)).Rule);

    [Fact]
    public void A_pet_shop_with_a_clinic_is_one_too() =>
        Assert.NotNull(Judged(("shop", "pet"), ("amenity", "veterinary"), ("name", "Asha Pet Clinic")).Listing);

    [Theory]
    [InlineData("80 Feet Road")]
    [InlineData("5th Cross")]
    [InlineData("100ft Road")]
    [InlineData("Nolan Street")]
    [InlineData("1st Main, 5th Cross")]
    [InlineData("Shopping Street")]
    [InlineData("27 Main")]
    [InlineData("34A Cross")]
    [InlineData("5B Road")]
    [InlineData("60 ft Road, 6 Block")]
    [InlineData("HSR Layout Sector 2, Phase 1")]
    [InlineData("NH 44")]
    [InlineData("SH-35")]
    [InlineData("೧೨ನೇ ಮುಖ್ಯ ರಸ್ತೆ")]
    public void A_street_s_name_is_kept(string street) =>
        Assert.Equal(street, Judged(("addr:street", $" {street} ")).Listing!.Street);

    [Theory]
    [InlineData("#12 5th Cross")]
    [InlineData("5th Cross #12")]
    [InlineData("#B, MG Road")]
    [InlineData("No. 12, 5th Cross")]
    [InlineData("12, 5th Cross")]
    [InlineData("12/3 5th Cross")]
    [InlineData("12-A 5th Cross")]
    [InlineData("12A, 5th Cross")]
    [InlineData("12 5th Cross")]
    [InlineData("MG Road, 12/3")]
    [InlineData("MG Road 12")]
    [InlineData("12B MG Road")]
    [InlineData("D-12, MG Road")]
    [InlineData("No12 MG Road")]
    [InlineData("No. 12 Main Road")]
    [InlineData("Shop No. A1, MG Road")]
    [InlineData("12 St Marks Road")] // a house on St Mark's, not a 12th road
    [InlineData("ನಂ. 12 ಎಂಜಿ ರಸ್ತೆ")]
    [InlineData("MG Road 560001")]
    [InlineData("12 A 5th Cross")]
    [InlineData("MG Road, 12")]
    [InlineData("MG Road, 12, Ashok Nagar")]
    [InlineData("MG Road No. 12")]
    [InlineData("Shop 3 MG Road")]
    [InlineData("Ground Floor MG Road")]
    [InlineData("MG Road Door A")]
    [InlineData("M")]
    [InlineData("MG Road 98765 43210")]
    [InlineData("MG Road asha.in")]
    public void A_street_with_a_house_number_or_a_contact_is_dropped_and_the_place_stays(string street) =>
        Assert.Null(Judged(("addr:street", street)).Listing!.Street);

    [Fact]
    public void A_street_longer_than_a_branch_can_hold_is_dropped()
    {
        // One character of the map that is written out as three: 300 characters there can be 302 here.
        var (fits, tooLong) = (new string('a', 297) + "\uFB03", new string('a', 298) + "\uFB03");

        Assert.Equal(300, Judged(("addr:street", fits)).Listing!.Street!.Length);
        Assert.Null(Judged(("addr:street", tooLong)).Listing!.Street);
    }

    [Fact]
    public void A_change_of_the_lists_takes_a_new_version_of_the_rules()
    {
        // Listings that an older version let in must be read again before they are shown (design §9.2). When this
        // fails, raise StarterPlaceRules.Version and write both new values here.
        var lists = StarterKinds.All.Select(kind => $"{kind.Key}>{kind.Value}").Concat(StarterKinds.Barred)
            .Concat(StarterPlaceRules.Lists).Concat(BarredWords.All).Order(StringComparer.Ordinal);

        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lists))));

        Assert.Equal((1, "d8ec8201ea66540a"), (StarterPlaceRules.Version, fingerprint[..16]));
    }

    private static StarterVerdict Judged(params (string Key, string Value)[] tags) =>
        StarterPlaceRules.Judge(Place(tags), Catalog());
}
