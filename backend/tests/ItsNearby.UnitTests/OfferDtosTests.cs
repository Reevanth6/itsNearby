using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-060 design §9.2: a provider's offer answer from its row, with freshness computed now (§7).</summary>
public sealed class OfferDtosTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);
    private static readonly Guid Category = Guid.Parse("0193b000-0000-7000-8000-000000000021");
    private static readonly CategoryFreshness DefaultWindows =
        new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90));

    private static OfferRow Row(string kind = "PRODUCT", string? stockStatus = null, int ageHours = 100) => new()
    {
        Id = Guid.CreateVersion7(),
        Item = new ItemRow
        {
            Id = Guid.CreateVersion7(), CategoryId = Category, Kind = kind, CanonicalName = "Ceiling fan",
            IdentityKey = "name:|ceiling fan|x", Attributes = """{"sweep_mm":1200}"""
        },
        Status = "DRAFT",
        Price = new OfferPrice("FIXED", 2499, null, null, null, null, null),
        PriceConfirmedAt = Now.UtcDateTime.AddHours(-ageHours),
        StockStatus = stockStatus,
        Attributes = """{"colour":"white"}""",
        CreatedAt = Now.UtcDateTime,
        UpdatedAt = Now.UtcDateTime
    };

    private static CategoryRuleBook Book(CategoryRules? rules) => new(_ => rules, DefaultWindows);

    private static CategoryRules Rules(bool isStockTracked, TimeSpan priceWindow) =>
        new(Category, "Fans", "MIXED", ["FIXED"], isStockTracked, false, false, false, false, [],
            DefaultWindows with { PriceFreshFor = priceWindow });

    [Fact]
    public void A_category_no_longer_visible_reads_by_the_platform_windows_and_still_shows_stock_it_has()
    {
        var offer = OfferDtos.From(Row(stockStatus: "IN_STOCK"), new FreshnessContext(Book(null), Now, true));
        var none = OfferDtos.From(Row(), new FreshnessContext(Book(null), Now, true));

        Assert.Equal("FRESH", offer.Price.Freshness); // 100 h against the default 30 days
        Assert.Equal(("IN_STOCK", "UNKNOWN"), (offer.Stock!.Status, offer.Stock.Freshness));
        Assert.Null(none.Stock);
        Assert.Equal(["colour", "sweep_mm"], offer.Attributes.Keys);
    }

    [Fact]
    public void The_category_s_windows_and_stock_tracking_decide_and_a_service_has_details_not_stock()
    {
        var tracked = OfferDtos.From(Row(), new FreshnessContext(Book(Rules(true, TimeSpan.FromHours(72))), Now, true));
        var untracked = OfferDtos.From(Row(stockStatus: "IN_STOCK"),
            new FreshnessContext(Book(Rules(false, TimeSpan.FromHours(72))), Now, true));
        var service = OfferDtos.From(Row(kind: "SERVICE"),
            new FreshnessContext(Book(Rules(true, TimeSpan.FromHours(72))), Now, false));

        Assert.Equal("AGING", tracked.Price.Freshness);
        Assert.Equal((null, "UNKNOWN"), (tracked.Stock!.Status, tracked.Stock.Freshness));
        Assert.Equal("IN_STOCK", untracked.Stock!.Status);
        Assert.Null(service.Stock);
        Assert.Equal(("STALE", "STALE"), (service.Price.Freshness, service.ServiceDetails!.Freshness));
        Assert.Equal("Ceiling fan", service.Title);
    }

    [Fact]
    public void After_the_business_changed_hands_an_old_confirmation_is_stale_and_a_missing_one_unknown()
    {
        // BUG-032 (ST-060 S-9): the last owner's word is old to the new one; what nobody ever confirmed isn't old.
        var context = new FreshnessContext(Book(null), Now, true) { ManagementChangedAt = Now.AddHours(-1) };
        var said = Row(ageHours: 2);

        var old = OfferDtos.From(said, context);
        var never = OfferDtos.From(said with { PriceConfirmedAt = null }, context);
        var since = OfferDtos.From(Row(ageHours: 0), context);

        Assert.Equal(("STALE", "UNKNOWN", "FRESH"),
            (old.Price.Freshness, never.Price.Freshness, since.Price.Freshness));
    }
}
