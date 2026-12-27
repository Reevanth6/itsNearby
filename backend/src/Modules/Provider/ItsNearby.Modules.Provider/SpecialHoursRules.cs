using System.Globalization;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.11 POST: a holiday, a closure or special hours over a date range (01 §4.6).</summary>
public sealed record AddSpecialHoursRequest(string? DateFrom, string? DateTo, string? Kind, string? OpensAt,
    string? ClosesAt, string? Note);

/// <summary>A checked special-hours row; the times as "HH:mm" for <c>time</c> columns, null for a closure.</summary>
public sealed record CheckedSpecialHours(DateOnly DateFrom, DateOnly DateTo, string Kind, string? OpensAt,
    string? ClosesAt, string? Note);

/// <summary>The <c>branch_special_hours.kind</c> values (03 §3.2).</summary>
public static class SpecialHoursKinds
{
    public const string Closed = SpecialDayKinds.Closed;
    public const string SpecialHours = SpecialDayKinds.SpecialHours;
    public const string EmergencyOnly = "EMERGENCY_ONLY";

    public static readonly IReadOnlyList<string> All = [Closed, SpecialHours, EmergencyOnly];
}

/// <summary>
/// API-40.11's checks (ST-053 design §3.3 as amended by §14; DEC-054 item 5; security review ST-053 S-5): dates are
/// <c>yyyy-MM-dd</c> calendar dates, from today (Asia/Kolkata) to at most <c>MaxDaysAhead</c> days ahead, the end on
/// or after the start; a closure has no times, the other kinds both (0032's <c>ck_special_times</c>). The note is
/// public (API-21.1), so it is one line of at most 200 characters with no contact details (DEC-032).
/// </summary>
public static class SpecialHoursRules
{
    public const int MaxNoteLength = 200;

    public static Result<CheckedSpecialHours> Check(AddSpecialHoursRequest request, DateOnly today, int maxDaysAhead)
    {
        if (DateOf(request.DateFrom) is not { } dateFrom || DateOf(request.DateTo) is not { } dateTo)
            return Fail("dateFrom", "dateFrom and dateTo are dates, as 2026-12-25.");
        if (dateFrom < today) return Fail("dateFrom", "dateFrom must be today or later.");
        if (dateTo > today.AddDays(maxDaysAhead))
            return Fail("dateTo", $"dateTo may be at most {maxDaysAhead} days ahead.");
        if (dateTo < dateFrom) return Fail("dateTo", "dateTo must be on or after dateFrom.");
        if (request.Kind is null || !SpecialHoursKinds.All.Contains(request.Kind))
            return Fail("kind", "kind must be CLOSED, SPECIAL_HOURS or EMERGENCY_ONLY.");
        var times = TimesOf(request);
        if (!times.IsSuccess) return Result<CheckedSpecialHours>.Fail(times.Error);
        var note = NoteOf(request.Note);
        if (!note.IsSuccess) return Result<CheckedSpecialHours>.Fail(note.Error);
        return Result<CheckedSpecialHours>.Ok(new CheckedSpecialHours(dateFrom, dateTo, request.Kind,
            times.Value.OpensAt, times.Value.ClosesAt, note.Value.Text));
    }

    private static Result<(string? OpensAt, string? ClosesAt)> TimesOf(AddSpecialHoursRequest request)
    {
        if (request.Kind == SpecialHoursKinds.Closed)
            return request.OpensAt is null && request.ClosesAt is null
                ? Result<(string?, string?)>.Ok((null, null))
                : Result<(string?, string?)>.Fail(Invalid("opensAt", "A closure has no opening or closing time."));
        var opensAt = HoursOfDay.MinutesOf(request.OpensAt, isClose: false);
        var closesAt = HoursOfDay.MinutesOf(request.ClosesAt, isClose: true);
        if (opensAt is null || closesAt is null)
            return Result<(string?, string?)>.Fail(Invalid("opensAt",
                "Special hours need opensAt and closesAt as HH:mm; 24:00 only as a closing time."));
        return opensAt == closesAt
            ? Result<(string?, string?)>.Fail(Invalid("closesAt", "The opening and closing times must differ."))
            : Result<(string?, string?)>.Ok((request.OpensAt, request.ClosesAt));
    }

    /// <summary>
    /// The note trimmed, or null when blank. A line break or another control character is refused like contact
    /// details (DEC-054 item 5), since the note is one public line; the length is counted after trimming (S-5).
    /// </summary>
    private static Result<NoteText> NoteOf(string? note)
    {
        if (note is null) return Result<NoteText>.Ok(new NoteText(null));
        // Before trimming, which would drop a trailing line break the provider typed.
        if (note.Any(char.IsControl)) return Result<NoteText>.Fail(ProviderErrors.ContactDetails("note"));
        if (!VisibleText.IsAllowed(note))
            return Result<NoteText>.Fail(Invalid("note", "note must hold no hidden characters."));
        var trimmed = note.Trim();
        if (trimmed.Length == 0) return Result<NoteText>.Ok(new NoteText(null));
        // The length before the patterns, so that they only ever read a short text (security scan 2026-12-26).
        if (trimmed.Length > MaxNoteLength)
            return Result<NoteText>.Fail(Invalid("note", $"note may be at most {MaxNoteLength} characters."));
        return ContactText.HasContactDetails(trimmed)
            ? Result<NoteText>.Fail(ProviderErrors.ContactDetails("note"))
            : Result<NoteText>.Ok(new NoteText(trimmed));
    }

    /// <summary>A <c>yyyy-MM-dd</c> date that exists (no 31 February), or null; never a timestamp.</summary>
    public static DateOnly? DateOf(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static Error Invalid(string field, string message) =>
        ProviderErrors.Validation(message) with { Errors = [new FieldError(field, "invalid", message)] };

    private static Result<CheckedSpecialHours> Fail(string field, string message) =>
        Result<CheckedSpecialHours>.Fail(Invalid(field, message));

    private sealed record NoteText(string? Text);
}
