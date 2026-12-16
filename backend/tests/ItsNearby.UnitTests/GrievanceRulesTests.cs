using ItsNearby.Modules.Support;

namespace ItsNearby.UnitTests;

/// <summary>ST-080 slice 1: grievance validation, ticket numbers and settings (LEG-01, design §3, §10).</summary>
public sealed class GrievanceRulesTests
{
    private const string Description = "The listing shows my home address, please remove it.";

    [Theory]
    [InlineData(-48, false, GrievanceSla.OnTrack)]
    [InlineData(-12, false, GrievanceSla.DueSoon)]
    [InlineData(0, false, GrievanceSla.Breached)]
    [InlineData(5, true, GrievanceSla.Met)]
    public void A_resolve_date_is_on_track_due_soon_breached_or_met(int hoursFromDueDate, bool isDecided,
        string expected)
    {
        var resolveBy = DateTimeOffset.UtcNow;
        Assert.Equal(expected, GrievanceSla.ResolveOf(resolveBy, isDecided ? resolveBy : null,
            resolveBy.AddHours(hoursFromDueDate)));
    }

    [Theory]
    [InlineData("meera@example.com", "m***@example.com")]
    [InlineData("not-an-email", "***")]
    [InlineData("@example.com", "***")]
    [InlineData(null, null)]
    public void An_email_shows_its_first_letter_and_domain_only(string? email, string? expected) =>
        Assert.Equal(expected, ContactMasks.Email(email));

    [Theory]
    [InlineData("+919845012345", "+91XXXXXX2345")]
    [InlineData("+14155550123", "+XXXXXXX0123")]
    [InlineData("+911234", "***")]
    [InlineData(null, null)]
    public void A_phone_shows_its_last_four_digits_only(string? phone, string? expected) =>
        Assert.Equal(expected, ContactMasks.Phone(phone));

    [Fact]
    public void An_acknowledgement_is_on_track_breached_or_no_longer_due()
    {
        var acknowledgeBy = DateTimeOffset.UtcNow;
        Assert.Equal((GrievanceSla.OnTrack, GrievanceSla.Breached, (string?)null),
            (GrievanceSla.AcknowledgeOf(acknowledgeBy, null, acknowledgeBy.AddHours(-1)),
                GrievanceSla.AcknowledgeOf(acknowledgeBy, null, acknowledgeBy),
                GrievanceSla.AcknowledgeOf(acknowledgeBy, acknowledgeBy, acknowledgeBy)));
    }

    [Theory]
    [InlineData("9845012345", "+919845012345")]
    [InlineData("+91 98450 12345", "+919845012345")]
    [InlineData("91-98450-12345", "+919845012345")]
    [InlineData("(98450) 12345", "+919845012345")]
    [InlineData("5845012345", null)]
    [InlineData("+14155550100", null)]
    [InlineData("98450", null)]
    public void A_phone_is_an_indian_mobile_however_it_is_written(string typed, string? expected) =>
        Assert.Equal(expected, GrievanceValidation.NormalisePhone(typed));

    [Theory]
    [InlineData(" Me@Example.COM ", "me@example.com")]
    [InlineData("no-at-sign", null)]
    [InlineData("two@@example.com", null)]
    [InlineData("me@nodot", null)]
    [InlineData(null, null)]
    public void An_email_is_trimmed_and_lower_cased_or_refused(string? typed, string? expected) =>
        Assert.Equal(expected, GrievanceValidation.NormaliseEmail(typed));

    [Fact]
    public void An_email_over_254_characters_or_a_missing_phone_is_refused()
    {
        Assert.Null(GrievanceValidation.NormaliseEmail(new string('a', 250) + "@x.in"));
        Assert.Null(GrievanceValidation.NormalisePhone(null));
    }

    [Theory]
    [InlineData(null, Description)]
    [InlineData("OTHER", null)]
    [InlineData("OTHER", "x")]
    public void A_missing_category_or_a_missing_short_or_long_description_is_refused(string? category,
        string? description)
    {
        var tooLong = description == "x" ? new string('x', 2001) : description;
        var request = new GrievanceRequest(category, null, null, tooLong, "me@example.com", null);

        Assert.False(GrievanceValidation.Check(request, isSignedIn: false).IsSuccess);
    }

    [Fact]
    public void A_signed_in_caller_may_give_no_contact_and_a_guest_may_not()
    {
        var request = new GrievanceRequest("OTHER", null, null, Description, null, null);

        Assert.True(GrievanceValidation.Check(request, isSignedIn: true).IsSuccess);
        Assert.Equal(GrievanceValidation.ContactRequired, GrievanceValidation.Check(request, isSignedIn: false).Error);
    }

    [Theory]
    [InlineData("SPAM", null, null)]
    [InlineData("CONTENT", "BUSINESS", null)]
    [InlineData("CONTENT", null, "0193d7a2-0000-7000-8000-000000000001")]
    [InlineData("CONTENT", "SHOP", "0193d7a2-0000-7000-8000-000000000001")]
    [InlineData("CONTENT", "BUSINESS", "not-a-uuid")]
    public void An_unknown_category_or_half_a_target_is_refused(string category, string? targetType,
        string? targetId)
    {
        var request = new GrievanceRequest(category, targetType, targetId, Description, "me@example.com", null);

        Assert.False(GrievanceValidation.Check(request, isSignedIn: false).IsSuccess);
    }

    [Fact]
    public void A_whole_target_is_kept_with_its_id()
    {
        var targetId = Guid.CreateVersion7();
        var request = new GrievanceRequest("CONTENT", "REVIEW", targetId.ToString(), $"  {Description}  ",
            "me@example.com", null);

        var grievance = GrievanceValidation.Check(request, isSignedIn: false).Value!;

        Assert.Equal(("REVIEW", targetId, Description), (grievance.TargetType, grievance.TargetId,
            grievance.Description));
    }

    [Fact]
    public void Ticket_numbers_are_random_without_look_alikes_and_typed_ones_are_normalised()
    {
        var numbers = Enumerable.Range(0, 1000).Select(_ => new TicketNumbers().New()).ToList();

        Assert.All(numbers, number => Assert.Matches("^GRV-[A-HJ-NP-Z2-9]{8}$", number));
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        Assert.Equal("GRV-ABCD2345", TicketNumbers.Normalise(" grv-abcd2345 "));
        Assert.Null(TicketNumbers.Normalise("GRV-ABCD0345")); // 0 is not in the alphabet
        Assert.Null(TicketNumbers.Normalise("XYZ-ABCD2345"));
        Assert.Null(TicketNumbers.Normalise(null));
        Assert.Null(TicketNumbers.Normalise("GRV-ABCD23456"));
    }

    [Theory]
    [InlineData("GuestPerDevicePerDay")]
    [InlineData("ResolveWithinDays")]
    [InlineData("LookupFailuresPerTicketPerHour")]
    [InlineData("PersonalDataKeptDays")]
    public void A_limit_under_one_stops_startup(string setting)
    {
        var options = new GrievanceOptions();
        typeof(GrievanceOptions).GetProperty(setting)!.SetValue(options, 0);

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal($"Support:Grievances:{setting} must be greater than 0 (was 0).", error.Message);
    }

    [Fact]
    public void The_defaults_are_the_provisional_sla_and_limits()
    {
        var options = new GrievanceOptions();
        options.EnsureValid();

        Assert.Equal((24, 15, 3, 3, 10, 200), (options.AcknowledgeWithinHours, options.ResolveWithinDays,
            options.GuestPerDevicePerDay, options.GuestPerIpPerDay, options.PerUserPerDay,
            options.GuestPerHourTotal));
        options.OfficerEmail = " ";
        Assert.Throws<InvalidOperationException>(options.EnsureValid);
        Assert.Throws<InvalidOperationException>(new GrievanceOptions { OfficerName = "" }.EnsureValid);
    }
}
