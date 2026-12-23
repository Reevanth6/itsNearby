using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-066 design §2 (A-1, UX-WEB-02): the words of an offer's page address.</summary>
public sealed class OfferSlugTests
{
    [Theory]
    [InlineData("Usha Ceiling Fan 1200 mm", "usha-ceiling-fan-1200-mm")]
    [InlineData("  AC -- repair & gas!  ", "ac-repair-gas")]
    [InlineData("Café crème", "caf-cr-me")]
    [InlineData("../../admin?x=<script>", "admin-x-script")]
    [InlineData("7", "7")]
    public void A_title_gives_lower_case_words_joined_by_single_hyphens(string title, string slug)
    {
        Assert.Equal(slug, OfferSlug.Of(title));
    }

    [Theory]
    [InlineData("ಫ್ಯಾನ್")]
    [InlineData("- – !")]
    [InlineData("")]
    public void A_title_with_no_latin_letter_or_digit_gives_none(string title)
    {
        Assert.Null(OfferSlug.Of(title));
    }

    [Fact]
    public void A_long_title_ends_at_a_word_within_the_limit()
    {
        var fifty = new string('a', 50);
        Assert.Equal($"{fifty}-123456789", OfferSlug.Of($"{fifty} 123456789 more"));
        Assert.Equal(fifty, OfferSlug.Of($"{fifty} 1234567890"));
        Assert.Equal(new string('b', OfferSlug.MaximumLength), OfferSlug.Of(new string('b', 150)));
    }

    [Fact]
    public void A_card_in_kannada_has_the_english_titles_slug()
    {
        var windows = new CategoryFreshness(TimeSpan.FromDays(1), TimeSpan.FromDays(1), TimeSpan.FromDays(1));
        var row = new PublicOfferRow
        {
            Id = Guid.CreateVersion7(), CategoryId = Guid.CreateVersion7(), Kind = "PRODUCT", Title = "Usha fan",
            TitleKn = "ಉಷಾ ಫ್ಯಾನ್", Attributes = "{}", PriceType = "QUOTE", Currency = "INR", Batches = "[]",
            ManagementStatus = "MANAGED"
        };
        var card = new PublicOfferCards.Reading(new CategoryRuleBook(_ => null, windows), DateTimeOffset.UnixEpoch,
            PublicOfferCards.Kannada).CardOf(row);
        Assert.Equal(("ಉಷಾ ಫ್ಯಾನ್", "usha-fan"), (card.Title, card.Slug));
    }
}
