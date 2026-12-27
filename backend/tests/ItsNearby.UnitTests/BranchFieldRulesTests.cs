using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051: a branch's text fields and a private address (01 §4.4, DEC-032; security review ST-051 S-6).
/// </summary>
public sealed class BranchFieldRulesTests
{
    private static readonly BranchTexts Valid = new("Meera Tailoring", "ಮೀರಾ ಟೈಲರಿಂಗ್", "12, 80 Feet Road",
        "560034");

    private static readonly PrivateAddressInput Home = new("4, 2nd Cross", "Koramangala 4th Block", "Near the temple",
        "560034", 12.93, 77.62);

    private static string Characters(int count) => new('a', count);

    [Fact]
    public void Valid_texts_come_back_trimmed_with_blanks_as_null()
    {
        var texts = BranchFieldRules.Check(new BranchTexts(" Meera Tailoring ", "  ", " 12, 80 Feet Road ",
            " 560034 "));

        Assert.True(texts.IsSuccess);
        Assert.Equal(new BranchTexts("Meera Tailoring", null, "12, 80 Feet Road", "560034"), texts.Value);
    }

    [Fact]
    public void The_longest_texts_pass()
    {
        var texts = BranchFieldRules.Check(new BranchTexts(Characters(120), Characters(120), Characters(300), null));

        Assert.True(texts.IsSuccess);
    }

    public static TheoryData<BranchTexts> BadTexts => new()
    {
        Valid with { Name = " M " },
        Valid with { Name = Characters(121) },
        Valid with { NameKn = Characters(121) },
        Valid with { AddressText = Characters(301) },
        Valid with { Name = "Meera\tTailoring" },
        Valid with { NameKn = "ಮೀರಾ\nಟೈಲರಿಂಗ್" },
        Valid with { AddressText = "12, 80 Feet Road\r\nNear the bus stop" },
        Valid with { Pincode = "110001" },
        Valid with { Pincode = "5600341" },
    };

    [Theory]
    [MemberData(nameof(BadTexts))]
    public void Bad_texts_are_refused(BranchTexts texts)
    {
        var result = BranchFieldRules.Check(texts);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }

    /// <summary>
    /// A right-to-left override turns round the words shown beside a name, and an invisible character makes two names
    /// look the same (VisibleText; security review ST-066 S-17).
    /// </summary>
    [Theory]
    [InlineData("name", "Meera\u202E Tailoring")]
    [InlineData("name", "Meera\u200BTailoring")]
    [InlineData("nameKn", "ಮೀರಾ\u2066 ಟೈಲರಿಂಗ್")]
    [InlineData("publicLocation.addressText", "12, 80 Feet Road\u2028Near the bus stop")]
    [InlineData("publicLocation.addressText", "12, 80 Feet Road\u3164")]
    public void A_hidden_character_in_a_public_text_is_refused_and_its_field_named(string field, string text)
    {
        var result = BranchFieldRules.Check(field switch
        {
            "name" => Valid with { Name = text },
            "nameKn" => Valid with { NameKn = text },
            _ => Valid with { AddressText = text }
        });

        var error = Assert.Single(result.Error!.Errors!);
        Assert.Equal((field, "invalid"), (error.Field, error.Code));
        Assert.DoesNotContain(text, result.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_joiners_that_Kannada_spelling_needs_and_emoji_are_kept()
    {
        var texts = BranchFieldRules.Check(Valid with { Name = "Meera ✂️ Tailoring", NameKn = "ರ\u200D್ಯಾ ಟೈಲರ್ಸ್" });

        Assert.Equal(("Meera ✂️ Tailoring", "ರ\u200D್ಯಾ ಟೈಲರ್ಸ್"), (texts.Value!.Name, texts.Value!.NameKn));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("nameKn")]
    [InlineData("publicLocation.addressText")]
    public void Contact_details_in_a_public_text_are_refused_and_named(string field)
    {
        // DEC-032: a guest would see them before signing in (ADR-12).
        const string withPhone = "Call 98450 12345";
        var texts = field switch
        {
            "name" => Valid with { Name = withPhone },
            "nameKn" => Valid with { NameKn = withPhone },
            _ => Valid with { AddressText = withPhone }
        };

        var result = BranchFieldRules.Check(texts);

        Assert.Equal(ProviderErrors.ContactDetailsNotAllowed, result.Error!.Code);
        Assert.Contains(field, result.Error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("560001", true)]
    [InlineData("562157", true)]
    [InlineData("561001", false)]
    [InlineData("56000", false)]
    [InlineData(null, false)]
    public void Bengaluru_pincodes_start_560_or_562(string? pincode, bool isBengaluru)
    {
        Assert.Equal(isBengaluru, BranchFieldRules.IsBengaluruPincode(pincode));
    }

    [Fact]
    public void A_private_address_comes_back_trimmed()
    {
        var address = BranchFieldRules.Check(Home with { Line1 = " 4, 2nd Cross ", Line2 = " ", Pincode = " 560034 " });

        Assert.True(address.IsSuccess);
        Assert.Equal(new PrivateAddressDto("4, 2nd Cross", null, "Near the temple", "560034", 12.93, 77.62),
            address.Value);
    }

    public static TheoryData<PrivateAddressInput> BadAddresses => new()
    {
        Home with { Line1 = null },
        Home with { Line1 = "  " },
        Home with { Line1 = Characters(121) },
        Home with { Line2 = Characters(121) },
        Home with { Landmark = Characters(121) },
        Home with { Pincode = null },
        Home with { Pincode = "400001" },
        Home with { Lat = null },
        Home with { Lon = null },
        Home with { Lat = -91 },
        Home with { Lon = 180.5 },
    };

    [Theory]
    [MemberData(nameof(BadAddresses))]
    public void A_bad_private_address_is_refused(PrivateAddressInput address)
    {
        var result = BranchFieldRules.Check(address);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }

    [Fact]
    public void A_private_address_may_have_no_point()
    {
        Assert.True(BranchFieldRules.Check(Home with { Lat = null, Lon = null }).IsSuccess);
    }

    [Theory]
    [InlineData(90.0, 180.0, true)]
    [InlineData(-90.0, -180.0, true)]
    [InlineData(null, null, true)]
    [InlineData(90.1, 0.0, false)]
    [InlineData(0.0, -180.1, false)]
    public void Points_are_in_range_up_to_the_poles_and_the_date_line(double? lat, double? lon, bool isInRange)
    {
        Assert.Equal(isInRange, BranchFieldRules.IsInRange(lat, lon));
    }
}
