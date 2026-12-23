using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-060 slice 4 (design §12, §23.11): a public offer card from its row in the cases a real row rarely reaches, a
/// category no longer visible, a product with no stock status, and a locality without a name in the language.
/// </summary>
public sealed class PublicOfferReadingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 6, 0, 0, TimeSpan.Zero);

    private static readonly CategoryFreshness PlatformWindows =
        new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90));

    private static readonly CategoryFreshness ShortWindows =
        new(TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    private static PublicOfferRow Row(string? stockStatus = "IN_STOCK") => new()
    {
        Id = Guid.CreateVersion7(),
        CategoryId = Guid.CreateVersion7(),
        Kind = "PRODUCT",
        Title = "Usha fan",
        Attributes = "{}",
        PriceType = "FIXED",
        PriceAmount = 2499,
        Currency = "INR",
        PriceConfirmedAt = Now.UtcDateTime.AddDays(-2),
        StockStatus = stockStatus,
        StockConfirmedAt = Now.UtcDateTime.AddDays(-2),
        Batches = "[]",
        ManagementStatus = "MANAGED"
    };

    private static PublicOfferCards.Reading Reading(CategoryRules? rules) =>
        new(new CategoryRuleBook(_ => rules, PlatformWindows), Now, "en");

    [Fact]
    public void A_category_no_longer_visible_reads_by_the_platform_windows()
    {
        // 01 §5.4: a category with no rules of its own (hidden since the offer was published) falls back to the
        // platform's windows; a two-day-old price is FRESH by 30 days, STALE by the category's one hour.
        var hidden = Reading(null).CardOf(Row());
        var shortRules = new CategoryRules(Guid.Empty, "Fans", "PRODUCT", ["FIXED"], true, false, false, false, false, [],
            ShortWindows);
        var ruled = Reading(shortRules).CardOf(Row());

        Assert.Equal(("FRESH", "STALE"), (hidden.Price.Freshness, ruled.Price.Freshness));
    }

    [Fact]
    public void Only_a_managed_businesss_product_with_a_stock_status_shows_stock()
    {
        // V2-LIF-03.1: a product without a status has nothing to show; a service never has stock; nobody answers
        // for the stock of a business that isn't MANAGED.
        var reading = Reading(null);

        Assert.NotNull(reading.CardOf(Row()).Stock);
        Assert.Null(reading.CardOf(Row(stockStatus: null)).Stock);
        Assert.Null(reading.CardOf(Row() with { Kind = "SERVICE" }).Stock);
        Assert.Null(reading.CardOf(Row() with { ManagementStatus = "UNMANAGED" }).Stock);
    }

    [Fact]
    public void An_hourly_price_carries_its_minimum_hours()
    {
        // 01 §5.2: HOURLY with a minimum; any other price type has none.
        var hourly = Row() with { PriceType = "HOURLY", PriceMinHours = 2 };

        Assert.Equal(2, Reading(null).CardOf(hourly).Price.MinHours);
        Assert.Null(Reading(null).CardOf(Row()).Price.MinHours);
    }

    [Theory]
    [InlineData("en", true, "Koramangala")]
    [InlineData("kn", true, "ಕೋರಮಂಗಲ")]
    [InlineData("kn", false, "Koramangala")]
    public void A_locality_is_named_in_the_requests_language_when_it_has_that_name(string locale, bool hasKannada,
        string expected)
    {
        var id = Guid.CreateVersion7();
        var vocabulary = new SearchVocabulary([],
            [new VocabularyLocality(id, "Koramangala", hasKannada ? "ಕೋರಮಂಗಲ" : null, [], 12.93, 77.62, true, 0)],
            [], PlatformWindows);

        Assert.Equal(expected, PublicOfferCards.LocalityNameOf(id, vocabulary, locale));
        Assert.Null(PublicOfferCards.LocalityNameOf(Guid.CreateVersion7(), vocabulary, locale));
        Assert.Null(PublicOfferCards.LocalityNameOf(null, vocabulary, locale));
    }
}
