using System.Diagnostics.CodeAnalysis;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>A value, or a problem+json error plus an optional Retry-After for 429 (03 §4.2, 4.3).</summary>
public sealed class Outcome<T>
{
    private Outcome(T? value, Error? error, int? retryAfterSeconds)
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

    public static Outcome<T> Ok(T value) => new(value, null, null);

    public static Outcome<T> Fail(Error error) => new(default, error, null);

    /// <summary>Retry-After is at least 1 second, so clients never retry in a tight loop.</summary>
    public static Outcome<T> RateLimited(int retryAfterSeconds) =>
        new(default, IdentityErrors.RateLimited, Math.Max(1, retryAfterSeconds));

    /// <summary>DEC-005: sending is paused after repeated provider failures; 503 with Retry-After.</summary>
    public static Outcome<T> Unavailable(int retryAfterSeconds) =>
        new(default, IdentityErrors.SendPaused, Math.Max(1, retryAfterSeconds));

    /// <summary>The same failure for a caller with a different success type.</summary>
    public Outcome<TOther> As<TOther>() => new(default, Error, RetryAfterSeconds);
}
