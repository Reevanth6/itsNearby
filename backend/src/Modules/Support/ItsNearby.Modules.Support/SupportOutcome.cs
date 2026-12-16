using System.Diagnostics.CodeAnalysis;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>A value, or an error with an optional Retry-After (03 §4.3: a 429 says when to retry).</summary>
internal sealed class SupportOutcome<T>
{
    private SupportOutcome(T? value, Error? error, int? retryAfterSeconds)
    {
        Value = value;
        Error = error;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public T? Value { get; }
    public Error? Error { get; }
    public int? RetryAfterSeconds { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static SupportOutcome<T> Ok(T value) => new(value, null, null);

    public static SupportOutcome<T> Fail(Error error) => new(default, error, null);

    /// <summary>Retry-After is at least 1 second, so clients never retry in a tight loop.</summary>
    public static SupportOutcome<T> RateLimited(TimeSpan retryAfter) =>
        new(default, SupportErrors.RateLimited, Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)));
}

internal static class SupportErrors
{
    public static readonly Error RateLimited =
        new(ErrorCodes.RateLimited, "Too many grievances from here today. Try again later.", 429);

    /// <summary>Every miss of a status lookup gives this, whatever the reason (security S-2).</summary>
    public static readonly Error TicketNotFound =
        new(ErrorCodes.NotFound, "No ticket matches that number and contact.", 404);
}
