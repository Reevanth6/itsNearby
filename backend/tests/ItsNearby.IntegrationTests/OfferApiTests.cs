using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 1: draft offers created, read and listed (API-50.3, API-50.4; design §4–§7, §9.1, §9.2; CAT-01,
/// CAT-02, CAT-06; security review S-3, S-5, S-11).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferApiTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task A_creator_adds_a_draft_product_with_its_price_and_stock_confirmed_now()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["sku"] = "FAN-1200";
        body["stockQuantity"] = 12;
        body["mrpAmount"] = 2999.5m;
        body["description"] = "Three blades, 1200 mm";

        var response = await CreateAsync(host, branch.Creator.Token, body);
        var created = await CreatedAsync(response);
        var read = await GetAsync(host, branch.Creator.Token, created.GetProperty("id").GetGuid());

        Assert.Null(response.Headers.ETag);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        Assert.Equal("DRAFT", created.GetProperty("status").GetString());
        Assert.Equal("Havells ceiling fan", created.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("titleOverride").ValueKind);
        Assert.Equal(branch.BusinessId, created.GetProperty("businessId").GetGuid());
        var price = created.GetProperty("price");
        Assert.Equal((2499m, 2999.5m, "INR", "FRESH"), (price.GetProperty("amount").GetDecimal(),
            price.GetProperty("mrp").GetDecimal(), price.GetProperty("currency").GetString(),
            price.GetProperty("freshness").GetString()));
        var stock = created.GetProperty("stock");
        Assert.Equal(("IN_STOCK", 12, "FRESH"), (stock.GetProperty("status").GetString(),
            stock.GetProperty("quantity").GetInt32(), stock.GetProperty("freshness").GetString()));
        Assert.Equal(JsonValueKind.Null, created.GetProperty("serviceDetails").ValueKind);
        Assert.Equal($"\"{created.GetProperty("version").GetInt32()}\"", read.Headers.ETag!.Tag);
        Assert.Equal(created.GetRawText(), (await ProviderApiTestHost.JsonAsync(read)).GetRawText());
        var offerId = created.GetProperty("id").GetGuid();
        Assert.Equal(("SET", branch.Creator.UserId), await PriceHistoryAsync(offerId));
        Assert.Equal(1, await ScalarAsync<int>(
            """
            SELECT count(*)::int FROM catalog.offer_stock_confirmations
            WHERE offer_id = @offerId AND actor_user_id = @user
            """,
            new { offerId, user = branch.Creator.UserId }));
        Assert.Equal(branch.Creator.UserId, await ScalarAsync<Guid>(
            "SELECT created_by FROM catalog.offers WHERE id = @offerId AND updated_by = created_by", new { offerId }));
    }

    [Fact]
    public async Task A_replayed_create_gets_the_same_answer_and_adds_nothing()
    {
        // API-03, architect A-9: the stored answer, with no ETag or Location to lose.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        var key = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };

        var first = await host.SendAsync(HttpMethod.Post, Offers, branch.Creator.Token, body, key);
        var replay = await host.SendAsync(HttpMethod.Post, Offers, branch.Creator.Token, body, key);

        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(await first.Content.ReadAsStringAsync()),
            JsonNode.Parse(await replay.Content.ReadAsStringAsync())));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @id",
            new { id = branch.BranchId }));
    }

    [Fact]
    public async Task A_class_lists_its_batches_and_its_service_details_are_confirmed()
    {
        // 08 G-3, owner Q7 and Q9: batches only where the category allows them; setting them confirms the details.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await DanceClassAsync(branch.BranchId);
        body["attributes"] = new { age_group = "AGE_5_TO_12", mode = "GROUP" };
        body["batches"] = new[]
        {
            new { days = new[] { "SAT", "TUE" }, startTime = "17:00", endTime = "18:00", level = "BEGINNER" }
        };

        var created = await CreatedOfferAsync(host, branch.Creator.Token, body);

        Assert.Equal(JsonValueKind.Null, created.GetProperty("stock").ValueKind);
        Assert.Equal("FRESH", created.GetProperty("serviceDetails").GetProperty("freshness").GetString());
        Assert.Equal("[{\"days\":[\"TUE\",\"SAT\"],\"startTime\":\"17:00\",\"endTime\":\"18:00\","
            + "\"ageGroup\":null,\"level\":\"BEGINNER\",\"note\":null}]",
            created.GetProperty("batches").GetRawText());
        Assert.Equal("""{"age_group":"AGE_5_TO_12","mode":"GROUP"}""", created.GetProperty("attributes").GetRawText());
        Assert.Equal(("month", "ತಿಂಗಳು"), (created.GetProperty("price").GetProperty("unit").GetString(),
            created.GetProperty("price").GetProperty("unitKn").GetString()));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.offer_service_confirmations WHERE offer_id = @id",
            new { id = created.GetProperty("id").GetGuid() }));
    }

    [Fact]
    public async Task Two_branches_offering_the_same_item_share_it_and_each_keeps_its_own_title()
    {
        // CAT-01, design §9.1, §9.4: the item is found by its identity key; a different name becomes the override.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var firstBody = await FanAsync(branch.BranchId);
        ((Dictionary<string, object?>)firstBody["newItem"]!)["nameKn"] = "ಹ್ಯಾವೆಲ್ಸ್ ಫ್ಯಾನ್";
        ((Dictionary<string, object?>)firstBody["newItem"]!)["gtin"] = "8901234567890";
        var secondBody = await FanAsync(sibling, name: "Havells Festiva fan", brand: " HAVELLS ",
            model: "festiva-1200");
        ((Dictionary<string, object?>)secondBody["newItem"]!)["nameKn"] = "ಫೆಸ್ಟಿವಾ ಫ್ಯಾನ್";
        var thirdBody = await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker");
        thirdBody["titleOverride"] = "Usha Striker";
        thirdBody["titleOverrideKn"] = "ಉಷಾ ಸ್ಟ್ರೈಕರ್";
        ((Dictionary<string, object?>)thirdBody["newItem"]!)["nameKn"] = "ಉಷಾ ಫ್ಯಾನ್";

        var first = await CreatedOfferAsync(host, branch.Creator.Token, firstBody);
        var second = await CreatedOfferAsync(host, branch.Creator.Token, secondBody);
        var third = await CreatedOfferAsync(host, branch.Creator.Token, thirdBody);

        Assert.Equal(first.GetProperty("catalogItemId").GetGuid(), second.GetProperty("catalogItemId").GetGuid());
        Assert.Equal(("Havells Festiva fan", "ಫೆಸ್ಟಿವಾ ಫ್ಯಾನ್"), (second.GetProperty("title").GetString(),
            second.GetProperty("titleKn").GetString()));
        Assert.Equal(("Havells Festiva fan", "ಫೆಸ್ಟಿವಾ ಫ್ಯಾನ್"), (second.GetProperty("titleOverride").GetString(),
            second.GetProperty("titleOverrideKn").GetString()));
        Assert.Equal(("Havells ceiling fan", "ಹ್ಯಾವೆಲ್ಸ್ ಫ್ಯಾನ್"), (first.GetProperty("title").GetString(),
            first.GetProperty("titleKn").GetString()));
        Assert.Equal(("Havells", "8901234567890"), (second.GetProperty("brand").GetString(),
            second.GetProperty("gtin").GetString()));
        Assert.Equal(("Usha Striker", "ಉಷಾ ಸ್ಟ್ರೈಕರ್"), (third.GetProperty("title").GetString(),
            third.GetProperty("titleKn").GetString()));
    }

    [Fact]
    public async Task A_platform_item_may_be_offered_and_another_business_item_is_not_found()
    {
        // S-1: another business's item id is the same 404 as a missing one, before any 409 could name it.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var other = await DraftBranchAsync(host);
        var theirs = await CreatedOfferAsync(host, other.Creator.Token, await FanAsync(other.BranchId));
        var platformItem = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO catalog.catalog_items (id, category_id, kind, canonical_name, identity_key, origin)
            VALUES (@platformItem, @fans, 'PRODUCT', 'Ceiling fan, 1200 mm', @key, 'ADMIN')
            """, new { platformItem, fans = await CategoryAsync("fans"), key = $"name:|ceiling fan|{platformItem}" });
        object ByItem(Guid itemId) => new
        {
            branchId = branch.BranchId, catalogItemId = itemId, priceType = "QUOTE", stockStatus = "UNKNOWN"
        };

        var platform = await CreatedOfferAsync(host, branch.Creator.Token, ByItem(platformItem));
        var again = await CreateAsync(host, branch.Creator.Token, ByItem(platformItem));
        var stolen = await CreateAsync(host, branch.Creator.Token,
            ByItem(theirs.GetProperty("catalogItemId").GetGuid()));
        var missing = await CreateAsync(host, branch.Creator.Token, ByItem(Guid.CreateVersion7()));

        Assert.Equal("Ceiling fan, 1200 mm", platform.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, platform.GetProperty("price").GetProperty("amount").ValueKind);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "conflict");
        await AssertProblemAsync(stolen, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Two_businesses_offering_the_same_product_each_get_their_own_item()
    {
        // S-1: find-or-create reads by owner and key, never by the key alone.
        await using var host = Host();
        var one = await DraftBranchAsync(host);
        var other = await DraftBranchAsync(host);

        var first = await CreatedOfferAsync(host, one.Creator.Token, await FanAsync(one.BranchId));
        var second = await CreatedOfferAsync(host, other.Creator.Token, await FanAsync(other.BranchId));
        var sibling = await SiblingBranchAsync(host, one);
        var again = await CreatedOfferAsync(host, one.Creator.Token, await FanAsync(sibling));

        Assert.NotEqual(first.GetProperty("catalogItemId").GetGuid(), second.GetProperty("catalogItemId").GetGuid());
        Assert.Equal(first.GetProperty("catalogItemId").GetGuid(), again.GetProperty("catalogItemId").GetGuid());
    }

    [Fact]
    public async Task A_sku_is_unique_in_its_branch_only()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var first = await FanAsync(branch.BranchId);
        first["sku"] = "FAN-1";
        var second = await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900");
        second["sku"] = "FAN-1";
        var elsewhere = await FanAsync(sibling);
        elsewhere["sku"] = "FAN-1";

        await CreatedOfferAsync(host, branch.Creator.Token, first);
        var clash = await CreateAsync(host, branch.Creator.Token, second);
        await CreatedOfferAsync(host, branch.Creator.Token, elsewhere);

        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Equal("sku", (await ProviderApiTestHost.JsonAsync(clash)).GetProperty("errors")[0].GetProperty("field")
            .GetString());
    }

    [Fact]
    public async Task A_category_decides_whether_it_takes_offers_and_which_prices()
    {
        // 08 §2, design §11: hidden or unknown, directory-only, restricted (owner Q5), then the price type and kind.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var directory = await ScalarAsync<Guid>("""
            SELECT category_id FROM taxonomy.category_profiles WHERE is_directory_only ORDER BY category_id LIMIT 1
            """);
        var restricted = await ScalarAsync<Guid>("""
            SELECT category_id FROM taxonomy.category_profiles
            WHERE is_restricted AND is_directory_only IS NOT TRUE AND category_id IS NOT NULL
            ORDER BY category_id LIMIT 1
            """);
        async Task<HttpResponseMessage> InCategory(Guid categoryId, string kind = "SERVICE", string type = "QUOTE")
        {
            var body = await FanAsync(branch.BranchId);
            body["newItem"] = new { categoryId, kind, name = "Consultation" };
            body["priceType"] = type;
            body.Remove("stockStatus");
            body.Remove("priceAmount");
            return await CreateAsync(host, branch.Creator.Token, body);
        }

        await AssertProblemAsync(await InCategory(Guid.CreateVersion7()), HttpStatusCode.UnprocessableEntity,
            "category_not_available");
        await AssertProblemAsync(await InCategory(directory), HttpStatusCode.UnprocessableEntity,
            "category_directory_only");
        await AssertProblemAsync(await InCategory(restricted), HttpStatusCode.UnprocessableEntity,
            "category_restricted");
        Assert.Equal("kind_not_allowed",
            (await FieldErrorsAsync(await InCategory(await CategoryAsync("fans"))))["newItem.kind"]);
        var hourlyFan = await FanAsync(branch.BranchId);
        hourlyFan["priceType"] = "HOURLY";
        await AssertProblemAsync(await CreateAsync(host, branch.Creator.Token, hourlyFan),
            HttpStatusCode.UnprocessableEntity, "price_type_not_allowed");
    }

    [Fact]
    public async Task Stock_batches_and_attributes_follow_the_category()
    {
        // §5, §6, S-3: a restaurant (MIXED, stock not tracked), a fan (no batches), sarees' defined attributes.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var meal = await FanAsync(branch.BranchId);
        meal["newItem"] = new { categoryId = await CategoryAsync("restaurants"), kind = "PRODUCT", name = "Thali" };
        var fan = await FanAsync(branch.BranchId);
        fan["batches"] = new[] { new { days = new[] { "MON" }, startTime = "10:00", endTime = "11:00" } };
        var saree = await FanAsync(branch.BranchId);
        saree["newItem"] = new
        {
            categoryId = await CategoryAsync("silk-sarees"), kind = "PRODUCT", name = "Mysore silk saree",
            attributes = new { fabric = "SILK" }
        };
        // colour is a saree attribute; sweep is not, so it is named only as "attributes" (security code review C-3).
        saree["attributes"] = new { colour = "Call 98450 12345", sweep = "x" };
        var service = await DanceClassAsync(branch.BranchId);
        service["stockStatus"] = "IN_STOCK";

        Assert.Equal("stock_not_tracked", (await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
            meal)))["stockStatus"]);
        meal.Remove("stockStatus");
        Assert.Equal(JsonValueKind.Null, (await CreatedOfferAsync(host, branch.Creator.Token, meal))
            .GetProperty("stock").ValueKind);
        Assert.Equal("batches_not_allowed", (await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
            fan)))["batches"]);
        Assert.Equal(new Dictionary<string, string>
        {
            ["newItem.attributes.fabric"] = "not_identity_attribute",
            ["attributes.colour"] = "contact_details_not_allowed", ["attributes"] = "unknown_attribute"
        }, await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, saree)));
        Assert.Equal("stock_not_applicable_to_service", (await FieldErrorsAsync(await CreateAsync(host,
            branch.Creator.Token, service)))["stockStatus"]);
    }

    [Fact]
    public async Task A_refused_contact_detail_never_reaches_an_item()
    {
        // S-3: the item's name is shared by the business's branches and never edited, so it is checked first.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await FanAsync(branch.BranchId, name: "Fans, call 98450 12345");

        var errors = await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, body));

        Assert.Equal("contact_details_not_allowed", errors["newItem.name"]);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.catalog_items WHERE owner_business_id = @id",
            new { id = branch.BusinessId }));
    }

    [Fact]
    public async Task A_create_must_be_shaped_right_and_can_t_publish_yet()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var publishing = await FanAsync(branch.BranchId);
        publishing["publish"] = true;
        var scheduled = await FanAsync(branch.BranchId);
        scheduled["validFrom"] = "2027-01-01T00:00:00Z";

        Assert.Equal(new Dictionary<string, string> { ["publish"] = "not_available" },
            await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, publishing)));
        Assert.Equal(new Dictionary<string, string> { ["validFrom"] = "not_available" },
            await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, scheduled)));
        Assert.Equal(new Dictionary<string, string> { ["catalogItemId"] = "required" },
            await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
                new { branchId = branch.BranchId, priceType = "QUOTE" })));
        Assert.Equal("required", (await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
            new { priceType = "QUOTE", newItem = new { name = "Fan" } })))["branchId"]);
        Assert.Equal(new Dictionary<string, string>
        {
            ["newItem.categoryId"] = "required", ["newItem.kind"] = "required", ["newItem.name"] = "required"
        }, await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
            new { branchId = branch.BranchId, priceType = "QUOTE", newItem = new { } })));
        Assert.Equal(new Dictionary<string, string> { ["newItem.kind"] = "required", ["newItem.name"] = "required" },
            await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, new
            {
                branchId = branch.BranchId, priceType = "QUOTE", newItem = new { categoryId = Guid.CreateVersion7() }
            })));
        Assert.Equal(new Dictionary<string, string> { ["newItem.name"] = "required" },
            await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, new
            {
                branchId = branch.BranchId, priceType = "QUOTE",
                newItem = new { categoryId = Guid.CreateVersion7(), kind = "SERVICE" }
            })));
        Assert.Equal("invalid", (await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
            new { branchId = 5, priceType = "QUOTE", catalogItemId = Guid.CreateVersion7() })))["branchId"]);
        Assert.Equal("invalid", (await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token,
            new { branchId = "not an id", priceType = "QUOTE", catalogItemId = Guid.CreateVersion7() })))["branchId"]);
        Assert.Equal(new Dictionary<string, string> { ["priceType"] = "required" },
            await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, new
            {
                branchId = branch.BranchId,
                newItem = new { categoryId = await CategoryAsync("dance-classes"), kind = "SERVICE", name = "Kathak" }
            })));
    }

    private async Task<(string ChangeKind, Guid Actor)> PriceHistoryAsync(Guid offerId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await Dapper.SqlMapper.QuerySingleAsync<(string, Guid)>(connection, """
            SELECT change_kind, actor_user_id FROM catalog.offer_price_history WHERE offer_id = @offerId
            """, new { offerId });
    }
}
