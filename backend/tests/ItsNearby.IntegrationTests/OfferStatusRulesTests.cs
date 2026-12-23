using System.Text.Json;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2, without a database: the publish checks (design §8, §23.5; S-2, A-11), the fields an
/// <c>OfferingChanged</c> names (§13.1), the confirm body (API-50.6, §7), the optional If-Match, and the freshness
/// filter's windows (C-7). In this project with the API tests of the same code, so both sides of each branch are
/// counted together (developer notes, "Both sides of a branch must be hit in one test project").
/// </summary>
public sealed class OfferStatusRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);
    private static readonly CategoryFreshness Windows =
        new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90));

    private static CategoryRules Rules(bool isStockTracked = true, string[]? priceTypes = null,
        bool isDirectoryOnly = false) =>
        new(Guid.NewGuid(), "Fans", "MIXED", priceTypes ?? ["FIXED", "QUOTE"], isStockTracked, isDirectoryOnly, false,
            false, false, [], Windows);

    private static PublishFacts Facts(CategoryRules? rules = null, string kind = "PRODUCT", string price = "FIXED",
        string? stock = "IN_STOCK", DateTimeOffset? validUntil = null, DateTimeOffset? confirmedAt = null,
        DateTimeOffset? expiredAt = null, bool isDraftCreator = false) =>
        new(kind, rules, price, stock, validUntil, confirmedAt ?? Now, expiredAt, isDraftCreator, Now);

    private static List<string> CodesOf(PublishFacts facts) =>
        PublishChecks.ErrorsOf(facts).Select(error => error.Code).ToList();

    [Fact]
    public void A_publishable_offer_passes_and_each_failure_is_named()
    {
        Assert.Empty(CodesOf(Facts(Rules())));
        Assert.Equal(["owner_required"], CodesOf(Facts(Rules(), isDraftCreator: true)));
        Assert.Equal(["category_not_available"], CodesOf(Facts(rules: null)));
        Assert.Equal(["category_not_available"], CodesOf(Facts(Rules(isDirectoryOnly: true))));
        Assert.Equal(["price_type_not_allowed"], CodesOf(Facts(Rules(priceTypes: ["QUOTE"]))));
        Assert.Equal(["price_type_not_allowed"], CodesOf(Facts(Rules(priceTypes: ["HOURLY"]), price: "HOURLY")));
        Assert.Empty(CodesOf(Facts(Rules(priceTypes: ["HOURLY"]), kind: "SERVICE", price: "HOURLY", stock: null)));
    }

    [Fact]
    public void Stock_is_missing_only_for_a_product_of_a_stock_tracked_category()
    {
        // Owner Q8: UNKNOWN is an answer; a service, or a product of a category that doesn't track stock, needs none.
        Assert.Equal(["stock_missing"], CodesOf(Facts(Rules(), stock: null)));
        Assert.Empty(CodesOf(Facts(Rules(), stock: "UNKNOWN")));
        Assert.Empty(CodesOf(Facts(Rules(isStockTracked: false), stock: null)));
        Assert.Empty(CodesOf(Facts(Rules(), kind: "SERVICE", stock: null)));
        Assert.False(PublishChecks.IsStockMissing(Facts(rules: null, stock: null)));
    }

    [Fact]
    public void The_end_date_and_an_expiry_are_checked_at_their_instants()
    {
        // A-11: an EXPIRED offer needs its price confirmed after the expiry, not at it.
        Assert.Equal(["valid_until_passed"], CodesOf(Facts(Rules(), validUntil: Now)));
        Assert.Empty(CodesOf(Facts(Rules(), validUntil: Now.AddTicks(10))));
        Assert.Equal(["price_not_recently_confirmed"],
            CodesOf(Facts(Rules(), confirmedAt: Now.AddDays(-1), expiredAt: Now.AddDays(-1))));
        Assert.Empty(CodesOf(Facts(Rules(), confirmedAt: Now, expiredAt: Now.AddTicks(-10))));
        var neverConfirmed = Facts(Rules(), expiredAt: Now.AddDays(-1)) with { PriceConfirmedAt = null };
        Assert.Equal(["price_not_recently_confirmed"], CodesOf(neverConfirmed));
    }

    private static OfferRow Row(Action<RowParts>? change = null)
    {
        var parts = new RowParts();
        change?.Invoke(parts);
        return new OfferRow
        {
            Id = Guid.Empty, Status = parts.Status, TitleOverride = parts.Title, TitleOverrideKn = parts.TitleKn,
            Description = parts.Description, DescriptionKn = parts.DescriptionKn, Attributes = parts.Attributes,
            Batches = parts.Batches, ValidUntil = parts.ValidUntil, Price = new OfferPrice("FIXED", 10, null, null,
                null, null, null),
            Item = new ItemRow
            {
                Id = Guid.Empty, CategoryId = parts.CategoryId, Kind = "PRODUCT", CanonicalName = "Fan",
                CanonicalNameKn = parts.ItemNameKn, Brand = parts.Brand, Model = "One",
                Attributes = parts.ItemAttributes, IdentityKey = "key"
            }
        };
    }

    private sealed class RowParts
    {
        public string Status { get; set; } = "PUBLISHED";
        public string? Title { get; set; }
        public string? TitleKn { get; set; }
        public string? ItemNameKn { get; set; }
        public string? Brand { get; set; } = "Havells";
        public Guid CategoryId { get; set; } = Guid.Empty;
        public string? Description { get; set; }
        public string? DescriptionKn { get; set; }
        public string Attributes { get; set; } = "{}";
        public string ItemAttributes { get; set; } = "{}";
        public string Batches { get; set; } = "[]";
        public DateTime? ValidUntil { get; set; }
    }

    private static readonly Confirmations NothingStated = new(null, false, false);

    [Fact]
    public void A_change_names_each_public_field_once_and_nothing_else()
    {
        var before = Row();

        Assert.Empty(OfferChanges.Between(before, Row(parts => parts.Attributes = "{ }"), NothingStated));
        Assert.Equal(["status"], OfferChanges.Between(before, Row(parts => parts.Status = "PAUSED"), NothingStated));
        Assert.Equal(["title"], OfferChanges.Between(before, Row(parts => parts.Title = "Breeze"), NothingStated));
        Assert.Equal(["title"], OfferChanges.Between(before, Row(parts => parts.TitleKn = "ಫ್ಯಾನ್"), NothingStated));
        Assert.Equal(["title"], OfferChanges.Between(before, Row(parts => parts.ItemNameKn = "ಫ್ಯಾನ್"),
            NothingStated));
        Assert.Equal(["title"], OfferChanges.Between(before, Row(parts => parts.Brand = null), NothingStated));
        Assert.Equal(["category"], OfferChanges.Between(before, Row(parts => parts.CategoryId = Guid.NewGuid()),
            NothingStated));
        Assert.Equal(["price", "stock", "serviceDetails"], OfferChanges.Between(before, before,
            new Confirmations("RECONFIRMED", true, true)));
        Assert.Equal(["validity"], OfferChanges.Between(before, Row(parts => parts.ValidUntil = DateTime.UtcNow),
            NothingStated));
        Assert.Equal(["description"], OfferChanges.Between(before, Row(parts => parts.Description = "New"),
            NothingStated));
        Assert.Equal(["description"], OfferChanges.Between(before, Row(parts => parts.DescriptionKn = "ಹೊಸ"),
            NothingStated));
        Assert.Equal(["attributes"], OfferChanges.Between(before, Row(parts => parts.Attributes = """{"a":1}"""),
            NothingStated));
        Assert.Equal(["attributes"], OfferChanges.Between(before,
            Row(parts => parts.ItemAttributes = """{"a":1}"""), NothingStated));
        Assert.Equal(["batches"], OfferChanges.Between(before, Row(parts => parts.Batches = "[{}]"),
            NothingStated));
    }

    private static Dictionary<string, string> ReadCodes(string json)
    {
        var read = ConfirmReader.Read(JsonDocument.Parse(json).RootElement);
        Assert.False(read.IsSuccess);
        return read.Error!.Errors!.ToDictionary(error => error.Field, error => error.Code);
    }

    [Fact]
    public void A_confirm_body_names_its_facts_and_stock_only_with_STOCK()
    {
        var read = ConfirmReader.Read(JsonDocument.Parse("""
            {"fields": ["STOCK", "PRICE", "STOCK"], "stockStatus": "LOW_STOCK", "stockQuantity": 0}
            """).RootElement).Value!;

        Assert.Equal((true, true, false, "LOW_STOCK", 0), (read.IsPrice, read.IsStock, read.IsServiceDetails,
            read.StockStatus.Value, read.StockQuantity.Value));
        Assert.Equal(new Dictionary<string, string> { [""] = "invalid" }, ReadCodes("[]"));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "required" }, ReadCodes("{}"));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "required" }, ReadCodes("""{"fields": "PRICE"}"""));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "required" }, ReadCodes("""{"fields": []}"""));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "invalid" }, ReadCodes("""{"fields": [1]}"""));
        Assert.Equal(new Dictionary<string, string> { ["stockStatus"] = "invalid" },
            ReadCodes("""{"fields": ["STOCK"], "stockStatus": "PLENTY"}"""));
        Assert.Equal(new Dictionary<string, string> { ["stockStatus"] = "invalid" },
            ReadCodes("""{"fields": ["STOCK"], "stockStatus": 3}"""));
        Assert.Equal(new Dictionary<string, string> { ["stockQuantity"] = "out_of_range" },
            ReadCodes("""{"fields": ["STOCK"], "stockQuantity": -1}"""));
        Assert.Equal(new Dictionary<string, string> { ["stockQuantity"] = "out_of_range" },
            ReadCodes("""{"fields": ["STOCK"], "stockQuantity": 1000001}"""));
        Assert.Equal(new Dictionary<string, string> { ["stockQuantity"] = "invalid" },
            ReadCodes("""{"fields": ["STOCK"], "stockQuantity": 1.5}"""));
        Assert.Equal(new Dictionary<string, string> { ["stockStatus"] = "invalid", ["stockQuantity"] = "invalid" },
            ReadCodes("""{"fields": ["PRICE"], "stockStatus": null, "stockQuantity": 2}"""));
    }

    [Fact]
    public void A_confirmation_must_fit_the_offer()
    {
        var product = Row(parts => parts.Status = "DRAFT");
        var service = product with { Item = product.Item with { Kind = "SERVICE" } };
        ConfirmRequest Stock(string? status = null) =>
            new(false, true, false, status is null ? default : Field<string?>.Sent(status), default);

        Assert.Equal(["fields stock_not_applicable_to_service"], Codes(ConfirmReader.CheckAgainst(Stock("IN_STOCK"),
            service, Rules())));
        Assert.Equal(["fields stock_not_tracked"], Codes(ConfirmReader.CheckAgainst(Stock("IN_STOCK"), product,
            Rules(isStockTracked: false))));
        Assert.Equal(["fields stock_not_tracked"], Codes(ConfirmReader.CheckAgainst(Stock("IN_STOCK"), product,
            null)));
        Assert.Equal(["stockStatus required"], Codes(ConfirmReader.CheckAgainst(Stock(), product, Rules())));
        Assert.Empty(ConfirmReader.CheckAgainst(Stock(), product with { StockStatus = "IN_STOCK" }, Rules()));
        Assert.Equal(["fields kind_not_allowed"], Codes(ConfirmReader.CheckAgainst(
            new ConfirmRequest(true, false, true, default, default), product, Rules())));
        Assert.Empty(ConfirmReader.CheckAgainst(new ConfirmRequest(true, false, true, default, default), service,
            Rules()));
    }

    [Fact]
    public void An_if_match_is_checked_only_when_it_is_sent()
    {
        Assert.True(IfMatch.None.Allows(4));
        Assert.True(new IfMatch(true, 4).Allows(4));
        Assert.False(new IfMatch(true, 3).Allows(4));
        Assert.False(new IfMatch(true, null).Allows(4));
    }

    [Fact]
    public void The_filter_s_windows_are_each_category_s_or_the_default_for_one_no_longer_visible()
    {
        var visible = Rules(isStockTracked: true) with
        {
            Freshness = new CategoryFreshness(TimeSpan.FromDays(90), TimeSpan.FromDays(2), TimeSpan.FromDays(60))
        };
        var hidden = Guid.NewGuid();
        var book = new CategoryRuleBook(id => id == visible.CategoryId ? visible : null, Windows);

        var windows = OfferListFilters.WindowsOf([visible.CategoryId, hidden], book);

        Assert.Equal([visible.CategoryId, hidden], windows.CategoryIds);
        Assert.Equal([TimeSpan.FromDays(90), TimeSpan.FromDays(30)], windows.PriceWindows);
        Assert.Equal([TimeSpan.FromDays(2), TimeSpan.FromHours(72)], windows.StockWindows);
        Assert.Equal([TimeSpan.FromDays(60), TimeSpan.FromDays(90)], windows.ServiceDetailsWindows);
        Assert.Equal([true, false], windows.AreStockTracked);
        Assert.Equal(Windows, windows.Defaults);
    }

    [Fact]
    public async Task A_handler_whose_access_filter_did_not_run_answers_404_not_500()
    {
        // Architect review of slice 2: the confirm's branch and body, a create's body, and a copy's body and business
        // come from the access filter through HttpContext.Items; without them the handler answers as to a stranger.
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        var onlyBody = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        onlyBody.Items["catalog.offer-body"] = JsonDocument.Parse("{}").RootElement;

        var confirm = await OfferEndpoints.ConfirmAsync(Guid.NewGuid(), context, null!);
        var confirmWithoutBranch = await OfferEndpoints.ConfirmAsync(Guid.NewGuid(), onlyBody, null!);
        var create = await OfferEndpoints.CreateAsync(context, null!);
        // A copy's body of the right shape without the business its first check found (ST-060 slice 5).
        var copyBody = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        copyBody.Items["catalog.offer-body"] = JsonSerializer.SerializeToElement(new
        {
            fromBranchId = Guid.NewGuid(), toBranchId = Guid.NewGuid(), offerIds = new[] { Guid.NewGuid() }
        });
        var copy = await OfferEndpoints.CopyAsync(context, null!, new CatalogOptions());
        var copyWithoutBusiness = await OfferEndpoints.CopyAsync(copyBody, null!, new CatalogOptions());

        Assert.All(new[] { confirm, confirmWithoutBranch, create, copy, copyWithoutBusiness }, result =>
            Assert.Equal(404,
                Assert.IsAssignableFrom<Microsoft.AspNetCore.Http.IStatusCodeHttpResult>(result).StatusCode));
    }

    private static List<string> Codes(IEnumerable<ItsNearby.SharedKernel.FieldError> errors) =>
        errors.Select(error => $"{error.Field} {error.Code}").ToList();
}
