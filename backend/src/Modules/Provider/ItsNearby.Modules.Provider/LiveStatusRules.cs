using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// An API-40.12 PUT: the status and how long it lasts, as one of the configured durations or <c>until: "CLOSING"</c>
/// (DEC-054 item 2). No time is taken from the client: the server's clock sets both ends (03 API-40.12).
/// </summary>
public sealed record SetLiveStatusRequest(string? Status, int? DurationHours, string? Until);

/// <summary>
/// A checked choice: a duration in hours, or until the open period ends when <see cref="DurationHours"/> is null.
/// </summary>
public sealed record LiveStatusChoice(string Status, int? DurationHours)
{
    public bool IsUntilClosing => DurationHours is null;
}

/// <summary>
/// API-40.12's answer: the status, its server times (01 §4.7) and its live-status tag (ST-054 design §9.2 item 2).
/// </summary>
public sealed record LiveStatusDto(string Status, DateTimeOffset SetAt, DateTimeOffset ExpiresAt, string Tag);

/// <summary>
/// <c>GET /v1/provider/live-status-options</c> (ST-054 design §9.2 item 3, architect Q7): what API-40.12 takes, so the
/// web and the phone offer the same choices, and how old a change queued offline may get before the phone asks
/// first (DEC-060 item 4).
/// </summary>
public sealed record LiveStatusOptionsDto(IReadOnlyList<int> DurationsHours, int DefaultHours, int MaxHours,
    bool IsUntilClosingOffered, int QueuedChangeAskAfterMinutes)
{
    /// <summary>DEC-054 item 2: "Until closing" is always one of the choices; whether it can be taken now is the
    /// schedule read's <c>untilClosingEndsAt</c>.</summary>
    public const bool IsUntilClosingAlwaysOffered = true;

    public static LiveStatusOptionsDto From(ProviderDashboardOptions options) =>
        new(options.LiveStatus.Durations, options.LiveStatus.DefaultDuration, options.LiveStatus.MaxHours,
            IsUntilClosingAlwaysOffered, options.LiveStatusQueue.AskAfterMinutes);
}

/// <summary>The <c>branch_live_status.status</c> values (03 §3.2).</summary>
public static class LiveStatuses
{
    public const string Available = "AVAILABLE";
    public const string Busy = "BUSY";
    public const string Unavailable = "UNAVAILABLE";

    public static readonly IReadOnlyList<string> All = [Available, Busy, Unavailable];
}

/// <summary>
/// API-40.12's request checks (DEC-054 item 2): a known status, and exactly one of a configured duration or
/// <c>until: "CLOSING"</c>. A duration outside the list (24 h included) is 400 <c>validation_failed</c>.
/// </summary>
public static class LiveStatusRules
{
    public const string UntilClosing = "CLOSING";

    public static Result<LiveStatusChoice> Check(SetLiveStatusRequest request, LiveStatusLimits limits)
    {
        if (request.Status is null || !LiveStatuses.All.Contains(request.Status))
            return Fail("status", "status must be AVAILABLE, BUSY or UNAVAILABLE.");
        if ((request.DurationHours is null) == (request.Until is null))
            return Fail("durationHours", "Send either durationHours or until, not both.");
        if (request.Until is { } until)
            return until == UntilClosing
                ? Result<LiveStatusChoice>.Ok(new LiveStatusChoice(request.Status, null))
                : Fail("until", "until must be CLOSING.");
        return limits.Durations.Contains(request.DurationHours!.Value)
            ? Result<LiveStatusChoice>.Ok(new LiveStatusChoice(request.Status, request.DurationHours))
            : Fail("durationHours", $"durationHours must be one of {string.Join(", ", limits.Durations)}.");
    }

    private static Result<LiveStatusChoice> Fail(string field, string message) =>
        Result<LiveStatusChoice>.Fail(ProviderErrors.Validation(message) with
        {
            Errors = [new FieldError(field, "invalid", message)]
        });
}
