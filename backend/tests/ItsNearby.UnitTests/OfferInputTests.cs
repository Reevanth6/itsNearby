using System.Text.Json;
using ItsNearby.Modules.Catalog;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-060 slice 1: an <c>OfferUpsert</c> body read and checked field by field (design §4–§6, §9.1, §9.3; security
/// review S-3, S-11).
/// </summary>
public sealed class OfferInputTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);

    private static JsonElement Body(object body) => JsonSerializer.SerializeToElement(body);

    private static JsonElement Body(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static OfferInput Create(object body)
    {
        var read = OfferInputReader.ForCreate(Body(body));
        Assert.True(read.IsSuccess);
        return read.Value;
    }

    /// <summary>The codes the field checks give, by field.</summary>
    private static Dictionary<string, string> Codes(Result<OfferInput> result) =>
        result.IsSuccess ? [] : result.Error.Errors!.ToDictionary(error => error.Field, error => error.Code);

    private static Dictionary<string, string> FieldCodesOf(object body, CatalogOptions? options = null) =>
        Codes(OfferFieldRules.Check(Create(body), new FieldCheck(options ?? new CatalogOptions(), Now)));

    [Fact]
    public void Absent_null_and_a_value_are_three_different_things()
    {
        var input = OfferInputReader.ForPatch(Body("""{"sku": null, "titleOverride": "Steel fan"}""")).Value!;

        Assert.False(input.Description.IsSet);
        Assert.True(input.Sku.IsSet);
        Assert.Null(input.Sku.Value);
        Assert.Equal("Steel fan", input.TitleOverride.Value);
        Assert.Equal("kept", input.Description.Or("kept"));
        Assert.Null(input.Sku.Or("kept"));
    }

    [Fact]
    public void A_value_of_the_wrong_type_is_named_by_its_field_and_never_echoed()
    {
        var result = OfferInputReader.ForCreate(Body("""
            {"branchId": "9845012345", "priceAmount": "12", "priceMinHours": 2.5, "stockQuantity": 99999999999,
             "attributes": [], "batches": {}, "validUntil": "2027-01-01T00:00:00", "publish": "yes",
             "newItem": {"categoryId": 7, "name": 9845012345}}
            """));

        Assert.Equal(new Dictionary<string, string>
        {
            ["branchId"] = "invalid", ["priceAmount"] = "invalid", ["priceMinHours"] = "invalid",
            ["stockQuantity"] = "invalid", ["attributes"] = "invalid", ["batches"] = "invalid",
            ["validUntil"] = "invalid", ["publish"] = "invalid", ["newItem.categoryId"] = "invalid",
            ["newItem.name"] = "invalid"
        }, Codes(result));
        Assert.DoesNotContain(result.Error!.Errors!, error => error.Message.Contains("98450"));
    }

    [Fact]
    public void A_body_that_is_not_an_object_or_a_new_item_that_is_not_one_is_refused()
    {
        Assert.Equal("validation_failed", OfferInputReader.ForCreate(Body("[]")).Error!.Code);
        Assert.Equal(new Dictionary<string, string> { ["newItem"] = "invalid" },
            Codes(OfferInputReader.ForCreate(Body("""{"newItem": "fan"}"""))));
        Assert.Null(OfferInputReader.ForCreate(Body("""{"newItem": null}""")).Value!.NewItem);
    }

    [Fact]
    public void Fields_of_later_stories_are_not_available_and_a_patch_cant_move_or_publish()
    {
        var create = OfferInputReader.ForCreate(Body("""
            {"templateId": "x", "validFrom": "2027-01-01T00:00:00Z", "mediaIds": ["m"], "publish": false}
            """));
        var patch = OfferInputReader.ForPatch(Body("""{"branchId": "x", "publish": true, "mediaIds": []}"""));

        Assert.Equal(new Dictionary<string, string>
        {
            ["templateId"] = "not_available", ["validFrom"] = "not_available", ["mediaIds"] = "not_available"
        }, Codes(create));
        Assert.Equal(new Dictionary<string, string> { ["branchId"] = "read_only", ["publish"] = "read_only" },
            Codes(patch));
        Assert.True(OfferInputReader.ForCreate(Body("""{"templateId": null, "validFrom": null, "publish": true}"""))
            .Value!.Publish);
        Assert.True(OfferInputReader.ForCreate(Body("""{"mediaIds": "none"}""")).IsSuccess);
    }

    [Fact]
    public void A_time_must_carry_its_offset_and_is_kept_in_utc()
    {
        var input = Create(new { validUntil = "2027-01-01T10:30:00+05:30" });

        Assert.Equal(new DateTimeOffset(2027, 1, 1, 5, 0, 0, TimeSpan.Zero), input.ValidUntil.Value);
        Assert.Equal(TimeSpan.Zero, input.ValidUntil.Value!.Value.Offset);
        Assert.Equal("invalid", Codes(OfferInputReader.ForCreate(Body("""{"validUntil": "not a time Z"}""")))
            ["validUntil"]);
    }

    [Fact]
    public void What_a_body_states_follows_the_fields_it_sends()
    {
        Assert.True(Create(new { mrpAmount = 10 }).StatesPrice);
        Assert.False(Create(new { sku = "A1" }).StatesPrice);
        Assert.True(Create(new { stockQuantity = 3 }).StatesStock);
        Assert.False(Create(new { priceType = "QUOTE" }).StatesStock);
        Assert.True(Create(new { newItem = new { attributes = new { } } }).StatesServiceDetails);
        Assert.True(Create(new { batches = Array.Empty<object>() }).StatesServiceDetails);
        Assert.False(Create(new { titleOverride = "Dance" }).StatesServiceDetails);
    }

    [Theory]
    [InlineData("98450 12345")]
    [InlineData("98450\n12345")]
    [InlineData("９８４５０１２３４５")]
    [InlineData("＋９１ ９８４５０ １２３４５")]
    [InlineData("೯೮೪೫೦೧೨೩೪೫")]
    [InlineData("call 98450-12-345")]
    [InlineData("98450_12345")]
    [InlineData("98450,12345")]
    [InlineData("98450*12345")]
    [InlineData("98450:12345")]
    [InlineData("98450\u200B12345")]
    [InlineData("98450\u200D12345")]
    [InlineData("meera@example.com")]
    [InlineData("meera at gmail dot com")]
    public void Every_public_text_refuses_a_phone_or_an_email(string contact)
    {
        // DEC-032, S-3: one case per field, each spelling of the ST-050 S-4 list.
        var codes = FieldCodesOf(new
        {
            titleOverride = $"Fan {contact}", titleOverrideKn = $"ಫ್ಯಾನ್ {contact}",
            description = $"Ask {contact}", descriptionKn = $"ಕೇಳಿ {contact}",
            newItem = new { name = $"Fan {contact}", nameKn = $"ಫ್ಯಾನ್ {contact}", brand = contact, model = contact }
        });

        foreach (var field in new[]
                 {
                     "titleOverride", "titleOverrideKn", "description", "descriptionKn", "newItem.name",
                     "newItem.nameKn", "newItem.brand", "newItem.model"
                 })
            Assert.Equal("contact_details_not_allowed", codes[field]);
    }

    [Theory]
    [InlineData("t.me/meerashop", true, true)]
    [InlineData("wa.me/c/AbCd", true, true)]
    [InlineData("chat.whatsapp.com/x", true, true)]
    [InlineData("telegram.me/shop", true, true)]
    [InlineData("tel:080", true, true)]
    [InlineData("MAILTO:shop", true, true)]
    [InlineData("instagram.com/meerashop", true, false)]
    [InlineData("https://meera", true, false)]
    [InlineData("www.meera", true, false)]
    [InlineData("meera.in", true, false)]
    [InlineData("No.1 quality, Rs.20 off, St.Marks Road", false, false)]
    public void Titles_refuse_any_link_and_descriptions_refuse_chat_links(string text, bool isTitleRefused,
        bool isDescriptionRefused)
    {
        var codes = FieldCodesOf(new { titleOverride = $"Fan {text}", description = $"Fan {text}" });

        Assert.Equal(isTitleRefused ? "link_not_allowed" : null, codes.GetValueOrDefault("titleOverride"));
        Assert.Equal(isDescriptionRefused ? "link_not_allowed" : null, codes.GetValueOrDefault("description"));
    }

    [Theory]
    [InlineData("Fan\u202E001", true, true)]
    [InlineData("Fan\u202A1", true, true)]
    [InlineData("Fan\u2066x\u2069", true, true)]
    [InlineData("Fan\u200Ex", true, true)]
    [InlineData("Fan\u200Fx", true, true)]
    [InlineData("Fan\u0000x", true, true)]
    [InlineData("Fan\u0007x", true, true)]
    [InlineData("Fan\tx", true, true)]
    [InlineData("Fan\u007Fx", true, true)]
    [InlineData("Fan\u0085x", true, true)]
    [InlineData("Fan\u009Fx", true, true)]
    [InlineData("Fan\nx", true, false)]
    [InlineData("Fan\r\nx", true, false)]
    [InlineData("ಕನ್\u200Cನಡ ಫ್ಯಾನ್\u200D", false, false)]
    [InlineData("Fan\u061Cx", true, true)]
    [InlineData("Fan\u2028x", true, true)]
    [InlineData("Fan\u2029x", true, true)]
    [InlineData("Fan\u200Bx", true, true)]
    [InlineData("Fan\u2060x", true, true)]
    [InlineData("Fan\u00ADx", true, true)]
    [InlineData("Fan\uFEFFx", true, true)]
    [InlineData("Fan\u180Ex", true, true)]
    [InlineData("Fan\u2065x", true, true)]
    [InlineData("Fan\u3164x", true, true)]
    [InlineData("Fan\uDB40\uDC41x", true, true)]
    [InlineData("Fan\u202Fx\u2010y", false, false)]
    public void Texts_refuse_control_and_bidi_characters_and_descriptions_keep_line_breaks(string text,
        bool isTitleRefused, bool isDescriptionRefused)
    {
        // DEC-062, security reviews ST-053 S-76 and S-83: every control, separator, format and blank-looking
        // character is refused, outside the BMP too; U+200C and U+200D (Kannada's joiners) pass.
        var codes = FieldCodesOf(new { titleOverride = text, description = text, titleOverrideKn = text });

        Assert.Equal(isTitleRefused ? "invalid" : null, codes.GetValueOrDefault("titleOverride"));
        Assert.Equal(isTitleRefused ? "invalid" : null, codes.GetValueOrDefault("titleOverrideKn"));
        Assert.Equal(isDescriptionRefused ? "invalid" : null, codes.GetValueOrDefault("description"));
    }

    [Theory]
    [InlineData("shop\u200D.com")]
    [InlineData("t\u200C.me/handle")]
    [InlineData("wa\u200D.me/1")]
    public void A_link_split_by_a_kannada_joiner_is_still_a_link(string link)
    {
        // Security review ST-053 S-83: the joiners are allowed, so the link checks read across them.
        var codes = FieldCodesOf(new { titleOverride = $"Fan {link}", description = $"Fan {link}" });

        Assert.Equal("link_not_allowed", codes["titleOverride"]);
        Assert.Equal(link.Contains("shop") ? null : "link_not_allowed", codes.GetValueOrDefault("description"));
    }

    [Fact]
    public void A_unit_may_hold_a_kannada_joiner()
    {
        Assert.Empty(FieldCodesOf(new { priceUnitKn = "ಕೆ\u200Cಜಿ", priceUnit = "per\u200Dkg" }));
    }

    [Fact]
    public void Units_attribute_texts_batch_notes_and_new_items_refuse_a_bidi_control_too()
    {
        const string reordered = "Silk\u202Eesuoh";
        var check = new FieldCheck(new CatalogOptions(), Now);
        var rules = new ItsNearby.Modules.Taxonomy.Contracts.CategoryRules(Guid.NewGuid(), "Weaving", "SERVICE", ["FIXED"],
            false, false, false, true, false, [new("weave", "TEXT", null, false, false)],
            new(TimeSpan.FromDays(30), TimeSpan.FromDays(3), TimeSpan.FromDays(90)));

        var codes = Codes(OfferFieldRules.Check(Create(new
        {
            priceUnit = reordered, descriptionKn = reordered,
            newItem = new { name = reordered, nameKn = reordered, brand = reordered, model = reordered }
        }), check));
        var attributeCheck = new FieldCheck(new CatalogOptions(), Now);
        AttributeRules.Check(Body(new { weave = reordered }), AttributeOwner.Offer, rules, attributeCheck);
        var batchCheck = new FieldCheck(new CatalogOptions(), Now);
        BatchRules.Read(Body(new[] { new { days = new[] { "MON" }, startTime = "09:00", endTime = "10:00",
            note = reordered } }), batchCheck);

        Assert.Equal(new Dictionary<string, string>
        {
            ["priceUnit"] = "invalid", ["descriptionKn"] = "invalid", ["newItem.name"] = "invalid",
            ["newItem.nameKn"] = "invalid", ["newItem.brand"] = "invalid", ["newItem.model"] = "invalid"
        }, codes);
        Assert.Equal("invalid", attributeCheck.Errors.Single().Code);
        Assert.Equal("invalid", batchCheck.Errors.Single().Code);
    }

    [Theory]
    [InlineData("98450 12345")]
    [InlineData("98450_12345")]
    [InlineData("98450\u200B12345")]
    [InlineData("೯೮೪೫೦೧೨೩೪೫")]
    public void Units_attribute_texts_and_batch_notes_refuse_a_phone_too(string contact)
    {
        // S-3, security code review C-1: the fields with one case each before get the spellings too.
        var check = new FieldCheck(new CatalogOptions(), Now);
        var rules = new ItsNearby.Modules.Taxonomy.Contracts.CategoryRules(Guid.NewGuid(), "Weaving", "SERVICE", ["FIXED"],
            false, false, false, true, false, [new("weave", "TEXT", null, false, false)],
            new(TimeSpan.FromDays(30), TimeSpan.FromDays(3), TimeSpan.FromDays(90)));

        var units = Codes(OfferFieldRules.Check(Create(new { priceUnit = contact, priceUnitKn = contact }), check));
        var attributeCheck = new FieldCheck(new CatalogOptions(), Now);
        AttributeRules.Check(Body(new { weave = contact }), AttributeOwner.Offer, rules, attributeCheck);
        var batchCheck = new FieldCheck(new CatalogOptions(), Now);
        BatchRules.Read(Body(new[] { new { days = new[] { "MON" }, startTime = "09:00", endTime = "10:00",
            note = contact } }), batchCheck);

        Assert.Equal("contact_details_not_allowed", units["priceUnit"]);
        Assert.Equal("contact_details_not_allowed", units["priceUnitKn"]);
        Assert.Equal("contact_details_not_allowed", attributeCheck.Errors.Single().Code);
        Assert.Equal("contact_details_not_allowed", batchCheck.Errors.Single().Code);
    }

    [Fact]
    public void Texts_are_stored_in_nfkc_trimmed_and_their_lengths_count_after_it()
    {
        var check = new FieldCheck(new CatalogOptions(), Now);
        var result = OfferFieldRules.Check(Create(new
        {
            titleOverride = "  Ｓｔｅｅｌ ｆａｎ ", sku = " SKU-1/a.b_c ", description = new string('d', 2001),
            newItem = new { name = "F", brand = new string('b', 61), model = new string('m', 81) }
        }), check);

        Assert.Equal(new Dictionary<string, string>
        {
            ["description"] = "too_long", ["newItem.name"] = "too_short", ["newItem.brand"] = "too_long",
            ["newItem.model"] = "too_long"
        }, Codes(result));
        var passed = OfferFieldRules.Check(Create(new { titleOverride = "  Ｓｔｅｅｌ ｆａｎ ", sku = " SKU-1/a.b_c " }),
            new FieldCheck(new CatalogOptions(), Now)).Value!;
        Assert.Equal("Steel fan", passed.TitleOverride.Value);
        Assert.Equal("SKU-1/a.b_c", passed.Sku.Value);
        Assert.Equal("required", FieldCodesOf(new { titleOverride = "   " })["titleOverride"]);
    }

    [Theory]
    [InlineData("month", null)]
    [InlineData("sq ft", null)]
    [InlineData("m²", null)]
    [InlineData("ತಿಂಗಳು", null)]
    [InlineData("per 1/2 kg", null)]
    [InlineData("12", "invalid")]
    [InlineData("1 2", "invalid")]
    [InlineData("kg!", "invalid")]
    [InlineData("\u200C", "invalid")]
    [InlineData("\u200C\u200D", "invalid")]
    [InlineData("./-", "invalid")]
    [InlineData("twenty-one characters", "too_long")]
    [InlineData("shop.in", "link_not_allowed")]
    [InlineData("9845012345", "contact_details_not_allowed")]
    public void A_unit_is_short_plain_text_and_never_digits_alone(string unit, string? code)
    {
        // 08 G-1, design §4.
        Assert.Equal(code, FieldCodesOf(new { priceUnit = unit }).GetValueOrDefault("priceUnit"));
        Assert.Equal(code, FieldCodesOf(new { priceUnitKn = unit }).GetValueOrDefault("priceUnitKn"));
    }

    [Theory]
    [InlineData(0, "out_of_range")]
    [InlineData(-1, "out_of_range")]
    [InlineData(10000000.01, "out_of_range")]
    [InlineData(10000000.00, null)]
    [InlineData(12.345, "invalid")]
    [InlineData(0.01, null)]
    public void An_amount_is_positive_up_to_a_crore_with_two_decimals_never_rounded(double amount, string? code)
    {
        var codes = FieldCodesOf(new
        {
            priceAmount = (decimal)amount, priceMaxAmount = (decimal)amount, mrpAmount = (decimal)amount
        });

        foreach (var field in new[] { "priceAmount", "priceMaxAmount", "mrpAmount" })
            Assert.Equal(code, codes.GetValueOrDefault(field));
    }

    [Fact]
    public void Numbers_codes_and_dates_are_checked_against_their_ranges()
    {
        var options = new CatalogOptions { MaxValidityDays = 30 };

        Assert.Equal(new Dictionary<string, string>
        {
            ["priceType"] = "invalid", ["stockStatus"] = "invalid", ["priceMinHours"] = "out_of_range",
            ["stockQuantity"] = "out_of_range", ["validUntil"] = "out_of_range", ["sku"] = "invalid",
            ["newItem.kind"] = "invalid", ["newItem.gtin"] = "invalid"
        }, FieldCodesOf(new
        {
            priceType = "fixed", stockStatus = "IN STOCK", priceMinHours = 25, stockQuantity = 1_000_001,
            validUntil = Now.AddDays(31), sku = "with space", newItem = new { kind = "MIXED", gtin = "１２３４５６７８" }
        }, options));
        Assert.Empty(FieldCodesOf(new
        {
            priceType = "HOURLY", stockStatus = "UNKNOWN", priceMinHours = 24, stockQuantity = 0,
            validUntil = Now.AddDays(30), newItem = new { kind = "SERVICE", gtin = "12345678901234" }
        }, options));
        Assert.Equal("out_of_range", FieldCodesOf(new { validUntil = Now, priceMinHours = 0 })["validUntil"]);
    }

    [Fact]
    public void A_null_clears_without_a_check()
    {
        Assert.Empty(Codes(OfferFieldRules.Check(OfferInputReader.ForPatch(Body("""
            {"titleOverride": null, "sku": null, "priceUnit": null, "priceAmount": null, "priceMinHours": null,
             "stockStatus": null, "validUntil": null, "newItem": {"gtin": null, "kind": null}}
            """)).Value!, new FieldCheck(new CatalogOptions(), Now))));
    }

    [Fact]
    public void A_create_names_its_branch_and_one_item_and_may_ask_to_publish()
    {
        Dictionary<string, string> ShapeOf(object body, bool isCreate = true)
        {
            var check = new FieldCheck(new CatalogOptions(), Now);
            OfferListFilters.CheckShape(Create(body), isCreate, check);
            return check.Errors.ToDictionary(error => error.Field, error => error.Code);
        }

        // Slice 2: publish is taken; its checks run on the planned offer (OfferLifecycleTests).
        Assert.Equal(new Dictionary<string, string> { ["branchId"] = "required", ["catalogItemId"] = "required" },
            ShapeOf(new { publish = true }));
        Assert.Equal("only_one",
            ShapeOf(new { catalogItemId = Guid.NewGuid(), newItem = new { name = "Fan" } },
                isCreate: false)["newItem"]);
        Assert.Empty(ShapeOf(new { branchId = Guid.NewGuid(), catalogItemId = Guid.NewGuid() }));
        Assert.Empty(ShapeOf(new { }, isCreate: false));
    }
}
