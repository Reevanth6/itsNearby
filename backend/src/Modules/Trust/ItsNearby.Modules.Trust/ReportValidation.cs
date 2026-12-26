using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Trust;

/// <summary>A report whose shape is right; whether its shop or item is public is
/// <see cref="ReportTargets"/>'s.</summary>
internal sealed record ValidReport(Guid BranchId, Guid? OfferId, string Reason, string? Details);

/// <summary>
/// Checks a report's body (ST-071 design §1, 02 SCR-MC-11). No message repeats what was sent, so a text never reaches a
/// response or a log through an error.
/// </summary>
internal static class ReportValidation
{
    public const int MinNeededLength = 10;
    public const int MaxLength = 500;
    public const int MaxNoteLength = 1000;

    public static readonly Error BranchRequired = ReportErrors.Invalid("branchId is required.");
    public static readonly Error ReasonInvalid = ReportErrors.Invalid("reason is not one of the reasons for this.");
    public static readonly Error DetailsInvalid =
        ReportErrors.Invalid($"details must be at most {MaxLength} characters, without control characters.");
    public static readonly Error DetailsNeeded =
        ReportErrors.Invalid($"details must say what happened, in {MinNeededLength} to {MaxLength} characters.");
    public static readonly Error NoteInvalid =
        ReportErrors.Invalid($"note must be at most {MaxNoteLength} characters, without control characters.");

    public static Result<ValidReport> Check(ReportRequest request)
    {
        if (request.BranchId is not { } branchId) return Result<ValidReport>.Fail(BranchRequired);
        if (!ReportReasons.Fits(request.Reason, isOffer: request.OfferId is not null))
            return Result<ValidReport>.Fail(ReasonInvalid);
        if (!TryText(request.Details, MaxLength, out var details)) return Result<ValidReport>.Fail(DetailsInvalid);
        if (ReportReasons.IsStaffOnly(request.Reason!) && (details?.Length ?? 0) < MinNeededLength)
            return Result<ValidReport>.Fail(DetailsNeeded);
        return Result<ValidReport>.Ok(new ValidReport(branchId, request.OfferId, request.Reason!, details));
    }

    /// <summary>The text trimmed, or null for none; false when it is too long or holds what can't be seen.</summary>
    public static bool TryText(string? typed, int maxLength, out string? text)
    {
        text = string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();
        return text is null || (text.Length <= maxLength && VisibleText.IsAllowed(text, allowsLineBreaks: true));
    }
}
