using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 3: API-40.9's request checks (01 §4.4; design §15.3), the public numbers 01 §4.5's phone rule
/// compares (DEC-050), and the "BranchContacts" limits.
/// </summary>
public sealed class BranchContactRulesTests
{
    private const string Mobile = "+919876543210";
    private const string OtherMobile = "+918123456789";
    private const string Landline = "+918041234567";

    private static ContactInput Phone(string value = Mobile, bool isPrimary = true) =>
        new(BranchContactKinds.Phone, value, isPrimary);

    private static ContactInput WhatsApp(string value = Mobile) => new(BranchContactKinds.WhatsApp, value, true);

    private static ContactInput Email(string value = "ravi@example.com") => new(BranchContactKinds.Email, value, true);

    private static Result<IReadOnlyList<BranchContactDto>> Check(params ContactInput?[] contacts) =>
        BranchContactRules.Check(new SetContactsRequest(contacts));

    private static string MessageOf(Result<IReadOnlyList<BranchContactDto>> result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        return result.Error.Message;
    }

    [Fact]
    public void Three_phones_a_whatsapp_number_and_an_email_are_kept_in_the_order_sent()
    {
        var contacts = Check(Phone(), Phone(OtherMobile, false), Phone(Landline, false), WhatsApp(OtherMobile),
            Email());

        Assert.True(contacts.IsSuccess);
        Assert.Equal([Mobile, OtherMobile, Landline, OtherMobile, "ravi@example.com"],
            contacts.Value.Select(contact => contact.Value));
        Assert.Equal([true, false, false, true, true], contacts.Value.Select(contact => contact.IsPrimary));
    }

    [Fact]
    public void The_list_is_required_and_holds_no_empty_contact()
    {
        Assert.Contains("list of contacts", MessageOf(BranchContactRules.Check(new SetContactsRequest(null))));
        Assert.Contains("list of contacts", MessageOf(Check(Phone(), null)));
    }

    [Fact]
    public void A_branch_has_at_least_one_phone()
    {
        Assert.Contains("at least one phone", MessageOf(Check()));
        Assert.Contains("at least one phone", MessageOf(Check(Email())));
    }

    [Theory]
    [InlineData("FAX")]
    [InlineData(null)]
    public void An_unknown_kind_is_refused(string? kind)
    {
        Assert.Contains("PHONE, WHATSAPP or EMAIL", MessageOf(Check(Phone(), new ContactInput(kind, Mobile, true))));
    }

    [Theory]
    [InlineData("9876543210")]
    [InlineData("+915876543210")]
    [InlineData("+9198765432101")]
    [InlineData("+91804123456")]
    [InlineData("+919876543210\n")]
    [InlineData(null)]
    public void A_phone_is_a_mobile_or_a_bengaluru_landline_in_e164(string? value)
    {
        // The table's ck_contact_value: +91 and a mobile, or +9180 and eight digits; a final newline is refused too.
        Assert.Contains("+91 and ten digits", MessageOf(Check(Phone(value!))));
    }

    [Theory]
    [InlineData("ravi")]
    [InlineData("ravi@example")]
    [InlineData("ravi @example.com")]
    [InlineData("ravi@example.com\n")]
    public void An_email_is_shaped_as_the_table_checks(string value)
    {
        Assert.Equal("That email address isn't valid.", MessageOf(Check(Phone(), Email(value))));
    }

    [Fact]
    public void An_email_is_at_most_254_characters()
    {
        var longest = new string('r', 242) + "@example.com";

        Assert.True(Check(Phone(), Email(longest)).IsSuccess);
        Assert.Equal("That email address isn't valid.", MessageOf(Check(Phone(), Email("r" + longest))));
    }

    [Fact]
    public void Each_kind_has_its_limit()
    {
        Assert.Contains("at most 3 PHONE", MessageOf(Check(Phone(), Phone(OtherMobile, false),
            Phone(Landline, false), Phone("+917012345678", false))));
        Assert.Contains("at most 1 WHATSAPP", MessageOf(Check(Phone(), WhatsApp(), WhatsApp())));
        Assert.Contains("at most 1 EMAIL", MessageOf(Check(Phone(), Email(), Email("meera@example.com"))));
    }

    [Fact]
    public void Each_kind_sent_has_exactly_one_primary()
    {
        Assert.Contains("exactly one PHONE", MessageOf(Check(Phone(), Phone(OtherMobile))));
        Assert.Contains("exactly one PHONE", MessageOf(Check(Phone(isPrimary: false))));
        Assert.Contains("exactly one EMAIL",
            MessageOf(Check(Phone(), new ContactInput(BranchContactKinds.Email, "ravi@example.com", false))));
    }

    [Fact]
    public void A_number_is_sent_once_per_kind()
    {
        Assert.Contains("PHONE twice", MessageOf(Check(Phone(), Phone(isPrimary: false))));
    }

    [Fact]
    public void The_whatsapp_number_is_one_of_the_phones()
    {
        // 01 §4.4: WhatsApp is a flag on a phone, shown as a link out.
        Assert.Contains("one of the branch's phones", MessageOf(Check(Phone(), WhatsApp(OtherMobile))));
    }

    [Fact]
    public void An_email_is_private_unless_sent_as_public_and_every_number_is_public()
    {
        // Security review ST-053 S-3, ST-041 S-5: the web's "Show this email publicly" tick starts unticked.
        var unticked = Check(Phone(), WhatsApp(), Email()).Value!;
        var ticked = Check(Phone(), Email() with { IsPublic = true }).Value!;
        var numbersSentAsPublic = Check(Phone() with { IsPublic = true }, WhatsApp() with { IsPublic = true }).Value!;

        Assert.Equal([true, true, false], unticked.Select(contact => contact.IsPublic));
        Assert.True(ticked[1].IsPublic);
        Assert.Equal([true, true], numbersSentAsPublic.Select(contact => contact.IsPublic));
        Assert.False(Check(Phone(), Email() with { IsPublic = false }).Value![1].IsPublic);
    }

    [Fact]
    public void A_phone_or_whatsapp_number_marked_private_is_refused()
    {
        // PROV-05: a branch's numbers are public; a private one would silently vanish from the profile.
        Assert.Contains("always public", MessageOf(Check(Phone() with { IsPublic = false })));
        Assert.Contains("always public", MessageOf(Check(Phone(), WhatsApp() with { IsPublic = false })));
    }

    [Fact]
    public void The_public_numbers_are_the_phones_and_the_whatsapp_number_not_the_email()
    {
        var contacts = Check(Phone(), Phone(OtherMobile, false), WhatsApp(), Email()).Value!;

        Assert.Equal(new HashSet<string> { Mobile, OtherMobile }, BranchContactRules.PhoneNumbersOf(contacts));
    }

    [Fact]
    public void Without_a_section_01_section_4_5s_limit_applies()
    {
        var options = BranchContactOptions.From(new ConfigurationBuilder().Build());

        Assert.Equal((3, 30), (options.PhoneChangesPer30Days, options.ChangeWindowDays));
        Assert.Equal(90, options.PreviousPhonesKeptDays); // 05 §4
    }

    [Theory]
    [InlineData("PhoneChangesPer30Days", "0")]
    [InlineData("ChangeWindowDays", "0")]
    [InlineData("PreviousPhonesKeptDays", "29")] // the database refuses to blank a number sooner (0082)
    [InlineData("PreviousPhonesKeptDays", "366")] // 900 for 90 would keep them for years
    public void A_limit_that_cannot_be_kept_stops_the_start(string key, string value)
    {
        Assert.Throws<InvalidOperationException>(() => BranchContactOptions.From(Settings(key, value)));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(365)]
    public void Earlier_numbers_may_be_kept_for_the_30_days_the_rule_counts_up_to_a_year(int days)
    {
        var options = BranchContactOptions.From(Settings("PreviousPhonesKeptDays", $"{days}"));

        Assert.Equal(days, options.PreviousPhonesKeptDays);
    }

    private static IConfiguration Settings(string key, string value) => new ConfigurationBuilder()
        .AddInMemoryCollection([new KeyValuePair<string, string?>($"{BranchContactOptions.Section}:{key}", value)])
        .Build();
}
