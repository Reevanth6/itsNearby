using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-121 design §4 (DEC-032, DEC-107): the links a business may ask customers to be shown. What staff read must be
/// what a browser opens.
/// </summary>
public sealed class WebsiteLinkTests
{
    private const string NotPlain = "invalid";

    [Theory]
    [InlineData("https://meera.example")]
    [InlineData("https://www.meera-tailors.co.in/shop?from=nearby#hours")]
    [InlineData("HTTPS://Meera.Example/")]
    [InlineData("https://meera.example:443/")]
    [InlineData("https://my_shop.example.com/a%20b")]
    [InlineData("https://ಅಂಗಡಿ.ಭಾರತ/")]
    [InlineData("https://xn--3rcf9cxbyj.xn--2scrj9c/")]
    public void The_plain_address_of_a_page_is_taken(string link) => Assert.Null(WebsiteLink.ProblemOf(link));

    [Theory]
    [InlineData("http://meera.example", "https_required")]
    [InlineData("meera.example", "https_required")]
    [InlineData("javascript:alert(1)//https://", "https_required")]
    [InlineData("https://", "https_required")]
    [InlineData("https://meera.example/a b", "https_required")]
    [InlineData("https://meera.example/a\tb", "https_required")]
    [InlineData("https://google.com@evil.example/", NotPlain)] // opens evil.example
    [InlineData("https://meera.example:8443/", NotPlain)]
    [InlineData("https://google.com\\@evil.example/", "https_required")] // Uri refuses this one by itself
    [InlineData("https://meera.example/a\\b", NotPlain)] // a browser reads the backslash as a slash
    [InlineData("https://meera.example/a\u200Bb", NotPlain)] // nothing shows between a and b
    [InlineData("https://meera.example/a\u200Db", NotPlain)]
    [InlineData("https://meera.example/\u202Egpj.exe", NotPlain)] // the rest is shown backwards
    [InlineData("https://localhost/", NotPlain)]
    [InlineData("https://intranet/", NotPlain)]
    [InlineData("https://meera.example./", NotPlain)]
    [InlineData("https://192.168.0.1/", NotPlain)]
    [InlineData("https://127.1/", NotPlain)]
    [InlineData("https://2130706433/", NotPlain)]
    [InlineData("https://0x7f.1/", NotPlain)]
    [InlineData("https://①②⑦.⓪.⓪.①/", NotPlain)] // 127.0.0.1 in circled digits
    [InlineData("https://[::1]/", NotPlain)]
    [InlineData("https://\u0300a.com/", NotPlain)] // a host that has no ASCII form
    [InlineData("https://wa.me/919845012345", "contact_details_not_allowed")]
    [InlineData("https://Chat.WhatsApp.com/abc", "contact_details_not_allowed")]
    [InlineData("https://ｗａ.me/919845012345", "contact_details_not_allowed")] // full-width letters open wa.me
    public void Any_other_link_is_refused_without_being_repeated(string link, string code)
    {
        var problem = WebsiteLink.ProblemOf(link);

        var error = Assert.Single(problem!.Errors!);
        Assert.Equal(("website", code), (error.Field, error.Code));
        // Security review ST-053 S-29.
        Assert.All([problem.Message, error.Message], text =>
        {
            Assert.DoesNotContain("example", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("9845012345", text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_link_has_at_most_500_characters()
    {
        const string start = "https://meera.example/";
        var longest = start + new string('a', WebsiteLink.MaximumLength - start.Length);

        Assert.Null(WebsiteLink.ProblemOf(longest));
        Assert.Equal("too_long", Assert.Single(WebsiteLink.ProblemOf(longest + "a")!.Errors!).Code);
    }

    [Theory]
    [InlineData("https://Meera.Example/shop", "meera.example")]
    [InlineData("https://shаrma.example/", "xn--shrma-5ve.example")] // its second a is Cyrillic
    [InlineData("https://google.com@evil.example/", "evil.example")]
    [InlineData("https://", null)]
    [InlineData("https://\u0300a.com/", null)]
    public void Staff_read_the_host_a_browser_opens(string link, string? host) =>
        Assert.Equal(host, WebsiteLink.HostOf(link));
}
