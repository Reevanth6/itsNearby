using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-053 slice a2: API-40.11's checks (01 §4.6; design §14; DEC-054 item 5; security review ST-053 S-5): dates from
/// today to a year ahead, times by kind, and a public one-line note without contact details.
/// </summary>
public sealed class SpecialHoursRulesTests
{
    private const int MaxDaysAhead = 365;
    private static readonly DateOnly Today = new(2026, 12, 19);

    private static AddSpecialHoursRequest Closed(string from = "2026-12-24", string to = "2026-12-25",
        string? note = null) => new(from, to, "CLOSED", null, null, note);

    private static Result<CheckedSpecialHours> Check(AddSpecialHoursRequest request) =>
        SpecialHoursRules.Check(request, Today, MaxDaysAhead);

    private static (string Code, string? Field) FailureOf(Result<CheckedSpecialHours> result)
    {
        Assert.False(result.IsSuccess);
        return (result.Error!.Code, result.Error.Errors?.Single().Field);
    }

    [Fact]
    public void A_closure_and_special_hours_are_kept_with_a_trimmed_note()
    {
        var closure = Check(Closed(note: "  Christmas  ")).Value!;
        var special = Check(new AddSpecialHoursRequest("2026-12-19", "2027-12-19", "EMERGENCY_ONLY", "20:00", "24:00",
            "   ")).Value!;

        Assert.Equal((new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 25), "CLOSED", (string?)null, "Christmas"),
            (closure.DateFrom, closure.DateTo, closure.Kind, closure.OpensAt, closure.Note));
        Assert.Equal(("20:00", "24:00", (string?)null), (special.OpensAt, special.ClosesAt, special.Note));
    }

    [Theory]
    [InlineData(null, "2026-12-25", "dateFrom")]
    [InlineData("2026-12-24", "25-12-2026", "dateFrom")]
    [InlineData("2027-02-29", "2027-03-01", "dateFrom")]
    [InlineData("2026-12-24T00:00", "2026-12-25", "dateFrom")]
    [InlineData("2026-12-18", "2026-12-25", "dateFrom")]
    [InlineData("2026-12-24", "2027-12-20", "dateTo")]
    [InlineData("2026-12-24", "2026-12-23", "dateTo")]
    public void Dates_run_from_today_to_a_year_ahead_end_on_or_after_the_start(string? from, string to,
        string field)
    {
        Assert.Equal((ErrorCodes.ValidationFailed, field), FailureOf(Check(Closed(from!, to))));
    }

    [Theory]
    [InlineData(null, null, null, "kind")]
    [InlineData("HOLIDAY", null, null, "kind")]
    [InlineData("CLOSED", "10:00", null, "opensAt")]
    [InlineData("CLOSED", null, "14:00", "opensAt")]
    [InlineData("SPECIAL_HOURS", null, "14:00", "opensAt")]
    [InlineData("SPECIAL_HOURS", "10:00", null, "opensAt")]
    [InlineData("SPECIAL_HOURS", "24:00", "14:00", "opensAt")]
    [InlineData("EMERGENCY_ONLY", "10:00", "10:00", "closesAt")]
    public void A_closure_has_no_times_and_the_other_kinds_two_that_differ(string? kind, string? opensAt,
        string? closesAt, string field)
    {
        var request = new AddSpecialHoursRequest("2026-12-24", "2026-12-24", kind, opensAt, closesAt, null);

        Assert.Equal((ErrorCodes.ValidationFailed, field), FailureOf(Check(request)));
    }

    [Theory]
    [InlineData("Call 98450 12345")]
    [InlineData("ring +91 98450-12345 after 6")]
    [InlineData("write to shop@example.com")]
    [InlineData("wa.me/919845012345")]
    [InlineData("Closed for Diwali\n")]
    [InlineData("Closed\tfor Diwali")]
    public void A_note_with_contact_details_or_a_control_character_is_refused(string note)
    {
        // Slice b (AC-b7): the refusal names the note in errors[], as every ContactDetails refusal does.
        Assert.Equal((ProviderErrors.ContactDetailsNotAllowed, "note"), FailureOf(Check(Closed(note: note))));
    }

    [Theory]
    [InlineData("Closed\u202E for Diwali")]
    [InlineData("Closed for\u200B Diwali")]
    public void A_note_with_a_hidden_character_is_refused_under_its_field(string note) =>
        Assert.Equal((ErrorCodes.ValidationFailed, "note"), FailureOf(Check(Closed(note: note))));

    [Fact]
    public void A_note_is_at_most_200_characters_after_trimming()
    {
        Assert.True(Check(Closed(note: $"  {new string('a', 200)}  ")).IsSuccess);
        Assert.Equal((ErrorCodes.ValidationFailed, "note"), FailureOf(Check(Closed(note: new string('a', 201)))));
    }

    [Fact]
    public void A_note_too_long_is_refused_for_its_length_before_it_is_read_for_contact_details()
    {
        // Security scan 2026-12-26: the patterns only ever read a note of 200 characters or fewer.
        var note = $"Call 98450 12345 {new string('a', 200)}";

        Assert.Equal((ErrorCodes.ValidationFailed, "note"), FailureOf(Check(Closed(note: note))));
    }
}
