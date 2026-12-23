using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-060 slice 1: the rules over a whole offer and its category (design §4–§6, §9.2, §11, §16; S-3, S-5, S-11, B-9).
/// </summary>
public sealed class OfferRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);
    private static readonly CategoryFreshness Windows =
        new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90));

    private static CategoryRules Rules(string kind = "MIXED", bool isStockTracked = true, bool areBatchesAllowed = true,
        string[]? priceTypes = null, IReadOnlyList<AttributeRule>? attributes = null) =>
        new(Guid.NewGuid(), "Plumbing", kind, priceTypes ?? ["FIXED", "STARTING_AT", "HOURLY", "QUOTE"],
            isStockTracked, false, false, areBatchesAllowed, false, attributes ?? [], Windows);

    private static FieldCheck NewCheck(CatalogOptions? options = null) => new(options ?? new CatalogOptions(), Now);

    private static Dictionary<string, string> CodesOf(FieldCheck check) =>
        check.Errors.ToDictionary(error => error.Field, error => error.Code);

    private static Dictionary<string, string> PriceCodes(OfferPrice price, string kind = "PRODUCT")
    {
        var check = NewCheck();
        OfferRules.Check(new OfferFacts(kind, price, null, null, []), Rules(), check);
        return CodesOf(check);
    }

    private static OfferPrice Price(string type, decimal? amount = 100, decimal? maximum = null, string? unit = null,
        string? unitKn = null, int? minHours = null, decimal? mrp = null) =>
        new(type, amount, maximum, unit, unitKn, minHours, mrp);

    [Fact]
    public void Each_price_type_takes_its_own_fields()
    {
        // Design §4's table.
        Assert.Empty(PriceCodes(Price("FIXED", unit: "month", unitKn: "ತಿಂಗಳು", mrp: 120)));
        Assert.Empty(PriceCodes(Price("STARTING_AT", maximum: 999, unit: "sq ft")));
        Assert.Empty(PriceCodes(Price("HOURLY", minHours: 2), "SERVICE"));
        Assert.Empty(PriceCodes(Price("QUOTE", amount: null)));
        Assert.Equal(new Dictionary<string, string> { ["priceType"] = "required" }, PriceCodes(Price(null!)));
    }

    [Fact]
    public void A_price_breaks_its_type_in_each_way_the_design_names()
    {
        Assert.Equal(new Dictionary<string, string>
        {
            ["priceAmount"] = "required_for_price_type", ["priceMaxAmount"] = "range_requires_starting_at",
            ["priceMinHours"] = "min_hours_hourly_only"
        }, PriceCodes(Price("FIXED", amount: null, maximum: 10, minHours: 2)));
        Assert.Equal(new Dictionary<string, string> { ["priceAmount"] = "required_for_price_type" },
            PriceCodes(Price("STARTING_AT", amount: null, maximum: 10)));
        Assert.Equal(new Dictionary<string, string> { ["priceMaxAmount"] = "range_not_above_amount" },
            PriceCodes(Price("STARTING_AT", maximum: 100)));
        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = "unit_not_allowed" },
            PriceCodes(Price("HOURLY", unit: "session"), "SERVICE"));
        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = "unit_not_allowed" },
            PriceCodes(Price("HOURLY", unitKn: "ಗಂಟೆ"), "SERVICE"));
        Assert.Equal(new Dictionary<string, string>
        {
            ["priceAmount"] = "price_forbidden_for_quote", ["priceMaxAmount"] = "price_forbidden_for_quote",
            ["mrpAmount"] = "price_forbidden_for_quote", ["priceUnit"] = "unit_not_allowed",
            ["priceMinHours"] = "min_hours_hourly_only"
        }, PriceCodes(Price("QUOTE", maximum: 5, unit: "kg", minHours: 1, mrp: 9)));
        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = "unit_not_allowed" },
            PriceCodes(Price("QUOTE", amount: null, unitKn: "ಕೆಜಿ")));
    }

    [Fact]
    public void An_mrp_is_for_a_product_never_below_its_price_and_a_kannada_unit_needs_an_english_one()
    {
        Assert.Equal("mrp_below_amount", PriceCodes(Price("FIXED", mrp: 99))["mrpAmount"]);
        Assert.Equal("mrp_products_only", PriceCodes(Price("FIXED", mrp: 120), "SERVICE")["mrpAmount"]);
        Assert.DoesNotContain("mrpAmount", PriceCodes(Price("FIXED", amount: null, mrp: 120)).Keys);
        Assert.Equal("required", PriceCodes(Price("FIXED", unitKn: "ತಿಂಗಳು"))["priceUnit"]);
    }

    [Theory]
    [InlineData("HOURLY", "PRODUCT", false)]
    [InlineData("HOURLY", "SERVICE", true)]
    [InlineData("STARTING_AT", "PRODUCT", true)]
    [InlineData("FIXED", "PRODUCT", true)]
    public void Hourly_is_for_services_and_the_category_list_decides_the_rest(string type, string kind,
        bool isAllowed)
    {
        Assert.Equal(isAllowed, OfferRules.IsPriceTypeAllowed(type, kind, Rules()));
        Assert.False(OfferRules.IsPriceTypeAllowed(type, kind, Rules(priceTypes: [])));
        Assert.False(OfferRules.IsPriceTypeAllowed("FIXED", kind, Rules(priceTypes: ["QUOTE"])));
    }

    [Fact]
    public void A_category_that_is_hidden_directory_only_or_restricted_takes_no_offers()
    {
        Assert.Equal("category_not_available", OfferRules.CategoryRefusal(null)!.Code);
        Assert.Equal("category_directory_only",
            OfferRules.CategoryRefusal(Rules() with { IsDirectoryOnly = true, IsRestricted = true })!.Code);
        Assert.Equal("category_restricted", OfferRules.CategoryRefusal(Rules() with { IsRestricted = true })!.Code);
        Assert.Null(OfferRules.CategoryRefusal(Rules()));
    }

    [Fact]
    public void Stock_is_for_tracked_products_and_batches_for_services_that_allow_them()
    {
        Dictionary<string, string> CodesFor(string kind, CategoryRules rules, string? status, int? quantity,
            int batches = 0)
        {
            var check = NewCheck();
            var batch = new OfferBatchDto(["MON"], "17:00", "18:00", null, null, null);
            OfferRules.Check(new OfferFacts(kind, Price("QUOTE", amount: null), status, quantity,
                Enumerable.Repeat(batch, batches).ToList()), rules, check);
            return CodesOf(check);
        }

        Assert.Empty(CodesFor("PRODUCT", Rules(), "IN_STOCK", 4));
        Assert.Equal("stock_not_applicable_to_service", CodesFor("SERVICE", Rules(), "IN_STOCK", null)["stockStatus"]);
        Assert.Equal("stock_not_tracked", CodesFor("PRODUCT", Rules(isStockTracked: false), null, 3)["stockQuantity"]);
        Assert.Equal("required", CodesFor("PRODUCT", Rules(), null, 3)["stockStatus"]);
        Assert.Empty(CodesFor("SERVICE", Rules(), null, null, batches: 2));
        Assert.Equal("batches_not_allowed", CodesFor("PRODUCT", Rules(), null, null, batches: 1)["batches"]);
        Assert.Equal("batches_not_allowed",
            CodesFor("SERVICE", Rules(areBatchesAllowed: false), null, null, batches: 1)["batches"]);
    }

    [Fact]
    public void A_batch_has_days_and_hours_on_one_day_and_only_the_class_codes()
    {
        var check = NewCheck(new CatalogOptions { MaxBatchesPerOffer = 3 });
        var batches = BatchRules.Read(JsonSerializer.SerializeToElement(new object[]
        {
            new { days = new[] { "SAT", "MON" }, startTime = "17:00", endTime = "18:30", ageGroup = "AGE_5_TO_12",
                level = "BEGINNER", note = "  Bring water ", seats = 10 },
            new { days = new[] { "MON", "MON" }, startTime = "18:00", endTime = "17:00", ageGroup = "KIDS",
                note = "Call 98450 12345" },
            "not a batch"
        }), check);

        Assert.Equal(["MON", "SAT"], batches[0].Days);
        Assert.Equal(new OfferBatchDto(batches[0].Days, "17:00", "18:30", "AGE_5_TO_12", "BEGINNER", "Bring water"),
            batches[0]);
        Assert.Equal(new Dictionary<string, string>
        {
            ["batches[1].days"] = "invalid", ["batches[1].endTime"] = "invalid", ["batches[1].note"] =
                "contact_details_not_allowed", ["batches[1].ageGroup"] = "invalid", ["batches[2]"] = "invalid"
        }, CodesOf(check));
    }

    [Fact]
    public void A_batch_missing_its_days_or_hours_or_with_a_bad_value_is_named_and_too_many_are_refused()
    {
        var check = NewCheck(new CatalogOptions { MaxBatchesPerOffer = 3 });
        BatchRules.Read(JsonSerializer.SerializeToElement(new object[]
        {
            new { startTime = "24:00", level = 3, note = 5 },
            new { days = Array.Empty<string>(), startTime = "07:00", endTime = "7:30", level = "EXPERT" },
            new { days = new object[] { 1 }, startTime = "07:00", endTime = "08:00" }
        }), check);
        var tooMany = NewCheck(new CatalogOptions { MaxBatchesPerOffer = 1 });
        var none = BatchRules.Read(JsonSerializer.SerializeToElement(new[] { new { }, new { } }), tooMany);

        Assert.Equal(new Dictionary<string, string>
        {
            ["batches[0].days"] = "required", ["batches[0].startTime"] = "invalid",
            ["batches[0].endTime"] = "invalid", ["batches[0].note"] = "invalid", ["batches[0].level"] = "invalid",
            ["batches[1].days"] = "invalid", ["batches[1].endTime"] = "invalid", ["batches[1].level"] = "invalid",
            ["batches[2].days"] = "invalid"
        }, CodesOf(check));
        Assert.Empty(none);
        Assert.Equal("too_many", CodesOf(tooMany)["batches"]);
    }

    private static readonly AttributeRule[] SareeAttributes =
    [
        new("fabric", "ENUM", ["SILK", "COTTON"], IsRequired: true, IsIdentity: false),
        new("weave", "TEXT", null, false, false),
        new("length_m", "UNIT_NUMBER", null, false, false),
        new("count", "NUMBER", null, false, false),
        new("is_handloom", "BOOLEAN", null, false, false),
        new("sku_code", "TEXT", null, false, IsIdentity: true),
        new("odd", "DATE", null, false, false),
        new("grade", "ENUM", null, false, false)
    ];

    [Fact]
    public void Attributes_are_the_categorys_keys_with_values_of_their_type()
    {
        var check = NewCheck();
        var stored = AttributeRules.Check(JsonSerializer.SerializeToElement(new
        {
            fabric = "SILK", weave = "  Ｍｙｓｏｒｅ ", length_m = 5.5, count = 2, is_handloom = true
        }), AttributeOwner.Offer, Rules(attributes: SareeAttributes), check);

        Assert.Empty(check.Errors);
        Assert.Equal("""{"count":2,"fabric":"SILK","is_handloom":true,"length_m":5.5,"weave":"Mysore"}""",
            stored.ToJsonString());
    }

    [Fact]
    public void An_attribute_out_of_place_or_of_the_wrong_value_is_named_and_not_stored()
    {
        var check = NewCheck();
        var stored = AttributeRules.Check(JsonSerializer.SerializeToElement(new
        {
            fabric = "WOOL", weave = "wa.me/shop", length_m = 9845012345L, count = (int?)null, is_handloom = "yes",
            sku_code = "A1", odd = "x", grade = "A"
        }), AttributeOwner.Offer, Rules(attributes: SareeAttributes), check);
        var item = NewCheck();
        AttributeRules.Check(JsonSerializer.SerializeToElement(new { fabric = "SILK", weave = 9845012345L }),
            AttributeOwner.Item, Rules(attributes: SareeAttributes), item);

        Assert.Empty(stored);
        Assert.Equal(new Dictionary<string, string>
        {
            ["attributes.count"] = "invalid", ["attributes.grade"] = "invalid",
            ["attributes.fabric"] = "invalid", ["attributes.is_handloom"] = "invalid",
            ["attributes.length_m"] = "invalid", ["attributes.odd"] = "invalid",
            ["attributes.sku_code"] = "identity_attribute", ["attributes.weave"] = "link_not_allowed"
        }, CodesOf(check));
        Assert.Equal(new Dictionary<string, string>
        {
            ["newItem.attributes.fabric"] = "not_identity_attribute",
            ["newItem.attributes.weave"] = "not_identity_attribute"
        }, CodesOf(item));
    }

    [Fact]
    public void An_unknown_key_is_never_named_back_and_a_number_stays_a_plain_amount()
    {
        // Security code review C-3 (S-11) and C-2.
        var check = NewCheck();
        var keys = new Dictionary<string, object> { ["call_98450_12345"] = "x", ["sweep"] = "y" };
        AttributeRules.Check(JsonSerializer.SerializeToElement(keys), AttributeOwner.Offer,
            Rules(attributes: SareeAttributes), check);
        var numbers = NewCheck();
        var stored = AttributeRules.Check(
            JsonSerializer.SerializeToElement(new { length_m = 10_000_000.00m, count = 1.5 }),
            AttributeOwner.Offer, Rules(attributes: SareeAttributes), numbers);
        var tooFine = NewCheck();
        AttributeRules.Check(JsonSerializer.SerializeToElement(new { count = 1.255 }), AttributeOwner.Offer,
            Rules(attributes: SareeAttributes), tooFine);

        Assert.All(check.Errors, error => Assert.Equal(("attributes", "unknown_attribute"), (error.Field, error.Code)));
        Assert.Equal(2, check.Errors.Count);
        Assert.Empty(numbers.Errors);
        Assert.Equal(2, stored.Count);
        Assert.Equal("attributes.count", tooFine.Errors.Single().Field);
    }

    [Fact]
    public void Required_attributes_are_on_the_item_or_the_offer_and_thirty_keys_at_most()
    {
        var rules = Rules(attributes:
            [.. SareeAttributes, new AttributeRule("model_year", "NUMBER", null, true, true)]);
        var missing = NewCheck();
        AttributeRules.CheckRequired(new(), new(), rules, missing);
        var tooMany = NewCheck();
        var many = Enumerable.Range(0, AttributeRules.MaxKeys + 1).ToDictionary(index => $"key_{index}", _ => "x");
        AttributeRules.Check(JsonSerializer.SerializeToElement(many), AttributeOwner.Offer, rules, tooMany);
        var none = NewCheck();

        Assert.Equal(new Dictionary<string, string>
        {
            ["attributes.fabric"] = "required", ["newItem.attributes.model_year"] = "required"
        }, CodesOf(missing));
        Assert.Equal("too_many", CodesOf(tooMany)["attributes"]);
        Assert.Empty(AttributeRules.Check(null, AttributeOwner.Item, rules, none));
        AttributeRules.CheckRequired(new() { ["model_year"] = 2024 }, new() { ["fabric"] = "SILK" }, rules, none);
        Assert.Empty(none.Errors);
    }

    [Fact]
    public void The_list_checks_its_filters_and_escapes_its_search()
    {
        Assert.Equal(["status", "freshness", "q"], OfferListFilters.Check(
            new OfferListFilter("REMOVED", "OLD", "   ", null, null), 60).Select(error => error.Field));
        Assert.Equal(["q"], OfferListFilters.Check(new OfferListFilter("DRAFT", "STALE_STOCK", new string('q', 61),
            null, null), 60).Select(error => error.Field));
        Assert.Empty(OfferListFilters.Check(new OfferListFilter(null, "STALE_PRICE", "fan", null, null), 60));
        Assert.Empty(OfferListFilters.Check(new OfferListFilter(null, null, null, null, null), 60));
        // DEC-062: one category by its id, one stock status, and the service-details freshness.
        Assert.Equal(["categoryId", "stockStatus"], OfferListFilters.Check(new OfferListFilter(null, null, null,
            null, null)
        { CategoryId = "fans", StockStatus = "in_stock" }, 60).Select(error => error.Field));
        Assert.Empty(OfferListFilters.Check(new OfferListFilter(null, "STALE_DETAILS", null, null, null)
        {
            CategoryId = Guid.NewGuid().ToString(), StockStatus = "UNKNOWN"
        }, 60));
        Assert.Equal([false, true, true], new[]
        {
            new OfferListFilter("DRAFT", null, "fan", null, 5) { CategoryId = Guid.NewGuid().ToString() },
            new OfferListFilter(null, "STALE_PRICE", null, null, null),
            new OfferListFilter(null, null, null, null, null) { StockStatus = "IN_STOCK" }
        }.Select(filter => filter.NeedsWindows));
        Assert.Equal(new OfferListFilter("DRAFT", "STALE_STOCK", "fan", "c", 5)
        {
            CategoryId = "id", StockStatus = "IN_STOCK"
        }, new OfferListQueryString("DRAFT", "STALE_STOCK", "fan", "c", 5, "id", "IN_STOCK").Filter);
        Assert.Equal(@"%50\% off \_x\\y%", OfferListFilters.ContainsPattern(@" 50% off _x\y "));
    }

    [Fact]
    public void Catalog_settings_are_checked_when_the_host_starts()
    {
        // B-9: a batch limit above ck_batches_array would be a 500 at the first long list; lesson: "0", a negative and
        // a non-number stop the start.
        CatalogOptions Read(string key, string value) => CatalogOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"Catalog:{key}"] = value }).Build());

        foreach (var key in new[]
                 { "MaxOffersPerBranch", "MaxItemsPerBusiness", "MaxBatchesPerOffer", "MaxValidityDays" })
        {
            Assert.Contains(key, Assert.Throws<InvalidOperationException>(() => Read(key, "0")).Message);
            Assert.Contains(key, Assert.Throws<InvalidOperationException>(() => Read(key, "-1")).Message);
            Assert.Throws<InvalidOperationException>(() => Read(key, "many"));
        }
        Assert.Contains("ck_batches_array",
            Assert.Throws<InvalidOperationException>(() => Read("MaxBatchesPerOffer", "11")).Message);
        Assert.Equal(10, Read("MaxBatchesPerOffer", "10").MaxBatchesPerOffer);
        Assert.Equal(1000, Read("MaxValidityDays", "1000").MaxOffersPerBranch);
    }

    [Fact]
    public void The_provider_write_limit_is_checked_when_the_host_starts()
    {
        ProviderWriteLimitOptions Read(string value) => ProviderWriteLimitOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimits:ProviderWritesPerUserPerMinute"] = value
            }).Build());

        Assert.Throws<InvalidOperationException>(() => Read("0"));
        Assert.Throws<InvalidOperationException>(() => Read("-5"));
        Assert.Throws<InvalidOperationException>(() => Read("lots"));
        Assert.Equal(3, Read("3").ProviderWritesPerUserPerMinute);
        Assert.Equal(120, ProviderWriteLimitOptions.From(new ConfigurationBuilder().Build())
            .ProviderWritesPerUserPerMinute);
    }

    [Fact]
    public void One_user_gets_the_limit_and_another_user_has_their_own()
    {
        using var limiter =
            new ProviderWriteLimiter(new ProviderWriteLimitOptions { ProviderWritesPerUserPerMinute = 2 });
        var first = Guid.NewGuid();

        Assert.Null(limiter.TryTake(first));
        Assert.Null(limiter.TryTake(first));
        var wait = limiter.TryTake(first);
        Assert.NotNull(wait);
        Assert.InRange(wait.Value, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        Assert.Null(limiter.TryTake(Guid.NewGuid()));
    }
}
