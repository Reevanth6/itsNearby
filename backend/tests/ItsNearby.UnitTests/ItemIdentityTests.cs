using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-060 design §9.1 and A-2: the item identity key.</summary>
public sealed class ItemIdentityTests
{
    private static readonly Guid Fans = Guid.Parse("0193b000-0000-7000-8000-000000000101");
    private static readonly Guid Groceries = Guid.Parse("0193b000-0000-7000-8000-000000000102");
    private static readonly IReadOnlyDictionary<string, string> NoAttributes = new Dictionary<string, string>();

    private static string KeyOf(string name, string? brand, string? model, Guid? category = null,
        string kind = "PRODUCT", IReadOnlyDictionary<string, string>? attributes = null) =>
        ItemIdentity.KeyOf(new ItemIdentityParts(category ?? Fans, kind, name, brand, model,
            attributes ?? NoAttributes));

    [Fact]
    public void Brand_and_model_make_the_exact_model_key_with_the_model_segment_closed()
    {
        var key = KeyOf("Havells fan", "Havells", "HS-1200");

        Assert.Equal($"havells|hs1200|{Fans:D}|product", key);
        // SR-4: "hs1200" must not prefix-match "hs12000".
        Assert.DoesNotContain("havells|hs1200|", KeyOf("Havells fan", "Havells", "HS 12000"));
    }

    [Fact]
    public void Without_both_brand_and_model_the_name_decides_so_two_products_of_a_brand_stay_two()
    {
        Assert.NotEqual(KeyOf("Tata Salt", "Tata", null, Groceries), KeyOf("Tata Tea", "Tata", null, Groceries));
        Assert.Equal($"name:tata|tata salt|{Groceries:D}|product", KeyOf("  Tata   Salt ", "Tata", null, Groceries));
        Assert.Equal($"name:|tata salt|{Groceries:D}|product", KeyOf("Tata Salt", null, "  ", Groceries));
    }

    [Fact]
    public void Another_category_or_kind_is_another_item()
    {
        var product = KeyOf("Fan repair", "Havells", "HS1200");

        Assert.NotEqual(product, KeyOf("Fan repair", "Havells", "HS1200", Groceries));
        Assert.NotEqual(product, KeyOf("Fan repair", "Havells", "HS1200", kind: "SERVICE"));
    }

    [Fact]
    public void Other_spellings_of_the_same_brand_and_model_are_one_key()
    {
        // Full-width letters and digits, Kannada and Devanagari digits, case and surrounding space (BUG-015 lesson).
        var plain = KeyOf("Fan", "Havells", "HS1200");

        Assert.Equal(plain, KeyOf("Fan", " ＨＡＶＥＬＬＳ ", "ＨＳ－１２００"));
        Assert.Equal(plain, KeyOf("Fan", "havells", "hs೧೨೦೦"));
        Assert.Equal(plain, KeyOf("Fan", "Havells\t", "HS.१२००\n"));
    }

    [Fact]
    public void Identity_attributes_are_sorted_by_key_and_change_the_key()
    {
        var attributes = new Dictionary<string, string> { ["sweep_mm"] = "1200", ["colour"] = " White " };

        var key = KeyOf("Fan", "Havells", "HS1200", attributes: attributes);

        Assert.Equal($"havells|hs1200|{Fans:D}|product|colour=white|sweep_mm=1200", key);
        Assert.NotEqual(key, KeyOf("Fan", "Havells", "HS1200",
            attributes: new Dictionary<string, string> { ["sweep_mm"] = "900", ["colour"] = "white" }));
        Assert.EndsWith("|colour=white", KeyOf("Fan", null, null,
            attributes: new Dictionary<string, string> { ["colour"] = "White" }));
    }

    [Fact]
    public void Kannada_letters_keep_their_vowel_signs()
    {
        Assert.Equal($"name:ಮೈಸೂರು|ಮೈಸೂರು ಸ್ಯಾಂಡಲ್|{Fans:D}|product", KeyOf("ಮೈಸೂರು ಸ್ಯಾಂಡಲ್", "ಮೈಸೂರು", null));
    }

    [Theory]
    [InlineData("Havells", "HS-1200")]
    [InlineData(" ＨＡＶＥＬＬＳ ", "hs ೧೨೦೦")]
    [InlineData("Crompton Greaves", "Aura Prime 1200")]
    public void The_model_prefix_starts_the_key_of_that_brand_and_model(string brand, string model)
    {
        // 07 SR-4, ST-060 design §23.14 item 2: search's prefix and the catalog's key come from one rule.
        var prefix = ItemIdentity.ModelPrefixOf(brand, model);

        Assert.NotNull(prefix);
        Assert.EndsWith("|", prefix);
        Assert.StartsWith(prefix, KeyOf("Fan", brand, model), StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_prefix_of_hs1200_does_not_start_the_key_of_hs12000()
    {
        Assert.Equal("havells|hs1200|", ItemIdentity.ModelPrefixOf("Havells", "HS-1200"));
        Assert.False(KeyOf("Fan", "Havells", "HS-12000").StartsWith("havells|hs1200|", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, "HS1200")]
    [InlineData("Havells", null)]
    [InlineData(" - ", "HS1200")]
    [InlineData("Havells", "--")]
    public void Without_a_brand_and_a_model_there_is_no_model_prefix(string? brand, string? model)
    {
        Assert.Null(ItemIdentity.ModelPrefixOf(brand, model));
    }
}
