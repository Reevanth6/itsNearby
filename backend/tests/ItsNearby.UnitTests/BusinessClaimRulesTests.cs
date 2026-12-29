using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-050 rules: contact text in public fields (DEC-032, security review ST-050 S-4), the duplicate check's phone
/// spellings (S-3), business fields (API-40.3) and the claim state machine (SM-02).
/// </summary>
public sealed class BusinessClaimRulesTests
{
    private static readonly Guid Plumbing = Guid.Parse("0193b000-0000-7000-8000-000000000011");

    private static readonly SearchVocabulary Vocabulary = new(
        [new VocabularyCategory(Plumbing, "SERVICE", "Plumbing", null, [], null,
            new CategoryFreshness(TimeSpan.FromDays(1), TimeSpan.FromDays(1), TimeSpan.FromDays(1)))],
        [], [], new CategoryFreshness(TimeSpan.FromDays(1), TimeSpan.FromDays(1), TimeSpan.FromDays(1)));

    [Theory]
    [InlineData("Call 9845012345")]
    [InlineData("Call 98450 12345")]
    [InlineData("Call 98450-12345")]
    [InlineData("Call 98.450.123.45")]
    [InlineData("Call ೯೮೪೫೦೧೨೩೪೫")]
    [InlineData("Call ９８４５０１２３４５")]
    [InlineData("Landline 080-2345-6789")]
    [InlineData("Line\n9845012345\n")]
    [InlineData("meera.tailors@gmail.com")]
    [InlineData("meera＠gmail．com")]
    [InlineData("meera at gmail dot com")]
    [InlineData("meera (at) gmail (dot) com")]
    [InlineData("meera[at]gmail[dot]com")]
    [InlineData("98450_12345")]
    [InlineData("98450,12345")]
    [InlineData("98450*12345")]
    [InlineData("98450:12345")]
    [InlineData("98450, 12345")]
    [InlineData("98450: 12345")]
    [InlineData("98450 , 12345")]
    [InlineData("98450–12345")]
    [InlineData("98450—12345")]
    [InlineData("98450·12345")]
    [InlineData("98450\u200B12345")]
    [InlineData("98450\u200D12345")]
    public void Contact_details_are_found_in_any_spelling(string text)
    {
        // Security code review ST-060 C-1: any non-letter between digits, invisible ones too; and what is found is
        // masked (developer lesson "a mask matches all that its detector does").
        Assert.True(ContactText.HasContactDetails(text));
        Assert.DoesNotContain("12345", ContactText.Mask($"note {text} end"));
    }

    [Theory]
    [InlineData("Sharma Plumbing since 1998")]
    [InlineData("Open 9 to 9, 7 days")]
    [InlineData("Pincode 560034")]
    [InlineData("Taps at home, done right")]
    [InlineData("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ೧೯೯೮")]
    [InlineData("Prices 1,500 to 2,000 and 3,500")]
    [InlineData("Open 10:00-13:00 and 16:00-20:00")]
    [InlineData(null)]
    [InlineData("")]
    public void Ordinary_text_is_not_contact_details(string? text) =>
        Assert.False(ContactText.HasContactDetails(text));

    [Theory]
    [InlineData("Prices 1,500 to 2,000 and 3,500")]
    [InlineData("Open 10:00-13:00 and 16:00-20:00")]
    public void Numbers_split_by_words_keep_their_text_when_masked(string text) =>
        Assert.Equal(text, ContactText.Mask(text));

    [Theory]
    [InlineData("Prices 1,500, 2,000, 3,500")]
    [InlineData("Open 10:00-13:00, 16:00-20:00")]
    public void Ten_digits_joined_only_by_punctuation_read_as_a_phone_by_design(string text) =>
        // Accepted cost (ST-060 design §23.7, architect review of slice 1): no separator may let a number through.
        Assert.True(ContactText.HasContactDetails(text));

    [Theory]
    [InlineData("Call 98450,12345, thanks", "Call [phone], thanks")]
    [InlineData("Call 98450, 12345 today", "Call [phone] today")]
    [InlineData("Call 98450 , 12345", "Call [phone]")]
    public void A_number_split_by_punctuation_is_masked_and_the_text_after_it_kept(string text, string masked) =>
        Assert.Equal(masked, ContactText.Mask(text));

    [Theory]
    [InlineData("9876543210")]
    [InlineData("+91 98765 43210")]
    [InlineData("91-98765-43210")]
    [InlineData("09876543210")]
    [InlineData("೯೮೭೬೫೪೩೨೧೦")]
    [InlineData("９８７６５４３２１０")]
    [InlineData(" 98765 43210\n")]
    public void Every_spelling_of_a_phone_is_one_value(string text) =>
        Assert.Equal("+919876543210", IndianPhone.ToE164(text));

    [Theory]
    [InlineData("12345")]
    [InlineData("0123456789")]
    [InlineData("+1 415 555 0100 22")]
    [InlineData("")]
    public void Something_that_is_not_an_indian_phone_has_no_value(string text) =>
        Assert.Null(IndianPhone.ToE164(text));

    [Fact]
    public void A_business_is_trimmed_and_its_primary_category_counted_once()
    {
        var result = BusinessFieldRules.Check(Fields(" Meera Tailors ", website: " https://meera.example "),
            Vocabulary);

        Assert.True(result.IsSuccess);
        Assert.Equal("Meera Tailors", result.Value.DisplayName);
        Assert.Equal("https://meera.example", result.Value.Website);
        Assert.Equal([Plumbing], result.Value.CategoryIds);
    }

    [Theory]
    [InlineData("M", "too_short")]
    [InlineData("Meera\nTailors", "invalid")]
    [InlineData("Meera\u202E Tailors", "invalid")]
    [InlineData("Meera\u200BTailors", "invalid")]
    public void A_bad_name_is_refused_under_its_field(string name, string code) =>
        AssertRefused(Fields(name), "displayName", code);

    [Fact]
    public void A_description_may_have_lines_but_no_hidden_character()
    {
        var lines = Fields("Meera Tailors") with { Description = "Blouses\r\nAlterations\nRepairs" };
        Assert.True(BusinessFieldRules.Check(lines, Vocabulary).IsSuccess);

        AssertRefused(lines with { Description = "Blouses\u202E and repairs" }, "description", "invalid");
        AssertRefused(lines with { DisplayNameKn = "ಮೀರಾ\u2066 ಟೈಲರ್ಸ್" }, "displayNameKn", "invalid");
        AssertRefused(lines with { LegalName = "Meera\u00AD Devi" }, "legalName", "invalid");
    }

    [Fact]
    public void Each_field_has_its_limit_and_is_named_in_the_error()
    {
        // ST-053 design §17.3, AC-b7: the web shows each problem under its field, so errors[] names it.
        var tooLong = new string('a', 121);
        (BusinessFields Fields, string Field, string Code)[] refused =
        [
            (Fields(tooLong), "displayName", "too_long"),
            (Fields("Meera Tailors") with { DisplayNameKn = "ಮೀರಾ\nಟೈಲರ್ಸ್" }, "displayNameKn", "invalid"),
            (Fields("Meera Tailors") with { LegalName = "Meera\nDevi" }, "legalName", "invalid"),
            (Fields("Meera Tailors") with { DisplayNameKn = tooLong }, "displayNameKn", "too_long"),
            (Fields("Meera Tailors") with { LegalName = new string('a', 201) }, "legalName", "too_long"),
            (Fields("Meera Tailors") with { Description = new string('a', 2001) }, "description", "too_long"),
            (Fields("Meera Tailors") with
            {
                CategoryIds = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToList()
            }, "categoryIds", "too_long"),
            (Fields("Meera Tailors") with { Description = "Call 98450 12345" }, "description",
                "contact_details_not_allowed")
        ];

        Assert.All(refused, refusal => AssertRefused(refusal.Fields, refusal.Field, refusal.Code));
    }

    [Fact]
    public void An_unknown_category_is_refused() =>
        AssertRefused(Fields("Meera Tailors") with { PrimaryCategoryId = Guid.NewGuid() }, "categoryIds", "invalid");

    [Theory]
    [InlineData("http://meera.example", "https_required")]
    [InlineData("https://wa.me/919845012345", "contact_details_not_allowed")]
    [InlineData("https://chat.whatsapp.com/abc", "contact_details_not_allowed")]
    [InlineData("not a url", "https_required")]
    public void A_website_must_be_https_and_not_a_chat_link(string website, string code) =>
        AssertRefused(Fields("Meera Tailors", website: website), "website", code);

    [Fact]
    public void A_website_from_before_a_rule_stops_no_other_edit_while_it_stays_the_same()
    {
        // ST-121 design §4: only a new link is checked; staff can't approve the old one (BusinessWebsiteDecider).
        const string stored = "https://meera.example:8443";
        var unchanged = Fields("Meera Tailors", website: $" {stored} ");

        Assert.Equal(stored, BusinessFieldRules.Check(unchanged, Vocabulary, keptWebsite: stored).Value?.Website);
        Assert.False(BusinessFieldRules.Check(unchanged, Vocabulary, keptWebsite: "https://b.example").IsSuccess);
        Assert.False(BusinessFieldRules.Check(unchanged, Vocabulary).IsSuccess);
    }

    [Theory]
    [InlineData("DRAFT", "SUBMITTED", ClaimActor.Claimant)]
    [InlineData("DRAFT", "WITHDRAWN", ClaimActor.Claimant)]
    [InlineData("INFO_REQUESTED", "IN_REVIEW", ClaimActor.Claimant)]
    [InlineData("REJECTED", "APPEALED", ClaimActor.Claimant)]
    [InlineData("IN_REVIEW", "APPROVED", ClaimActor.Moderator)]
    [InlineData("APPROVED", "REVOKED", ClaimActor.Moderator)]
    [InlineData("INFO_REQUESTED", "EXPIRED", ClaimActor.System)]
    [InlineData("DRAFT", "EXPIRED", ClaimActor.System)] // never sent in (DEC-099)
    public void Allowed_claim_moves(string from, string to, ClaimActor actor) =>
        Assert.True(ClaimStateMachine.CanMove(from, to, actor));

    [Theory]
    [InlineData("DRAFT", "APPROVED", ClaimActor.Claimant)] // INV-04: a claimant never approves
    [InlineData("SUBMITTED", "APPROVED", ClaimActor.Moderator)] // review comes first
    [InlineData("DRAFT", "EXPIRED", ClaimActor.Claimant)]
    [InlineData("SUBMITTED", "EXPIRED", ClaimActor.System)] // what waits on us never runs out
    [InlineData("WITHDRAWN", "WITHDRAWN", ClaimActor.Claimant)]
    [InlineData("APPROVED", "WITHDRAWN", ClaimActor.Claimant)]
    [InlineData("REJECTED", "SUBMITTED", ClaimActor.Claimant)]
    [InlineData("IN_REVIEW", "APPROVED", ClaimActor.System)] // no claim is approved automatically (PROV-03.3)
    public void Refused_claim_moves(string from, string to, ClaimActor actor) =>
        Assert.False(ClaimStateMachine.CanMove(from, to, actor));

    private static void AssertRefused(BusinessFields fields, string field, string code)
    {
        var result = BusinessFieldRules.Check(fields, Vocabulary);

        Assert.False(result.IsSuccess);
        var error = Assert.Single(result.Error.Errors!);
        Assert.Equal((field, code), (error.Field, error.Code));
        // Security review ST-053 S-29: a refusal never repeats what was sent (a phone number, a long text, a link),
        // so a problem logged or shown elsewhere holds none of it.
        string?[] sent = [fields.DisplayName, fields.DisplayNameKn, fields.LegalName, fields.Description,
            fields.Website];
        Assert.All(sent.OfType<string>().Where(text => text.Trim().Length > 0), text =>
        {
            Assert.DoesNotContain(text.Trim(), result.Error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(text.Trim(), error.Message, StringComparison.Ordinal);
        });
    }

    private static BusinessFields Fields(string name, string? website = null) =>
        new(name, null, null, Plumbing, [Plumbing], null, website);
}
