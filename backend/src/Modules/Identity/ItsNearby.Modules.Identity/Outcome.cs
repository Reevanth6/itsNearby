using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>A value, or a problem+json error plus an optional Retry-After for 429 (03 §4.2, 4.3).</summary>
public sealed record Outcome<T>(T? Value, Error? Error, int? RetryAfterSeconds = null)
{
    public bool IsSuccess => Error is null;

    public static Outcome<T> Ok(T value) => new(value, null);

    public static Outcome<T> Fail(Error error) => new(default, error);

    public static Outcome<T> RateLimited(int retryAfterSeconds) =>
        new(default, IdentityErrors.RateLimited, Math.Max(1, retryAfterSeconds));
}

/// <summary>Errors for the sign-in endpoints (03 §4.2, ID-02).</summary>
public static class IdentityErrors
{
    public const string OtpInvalid = "otp_invalid";
    public const string OtpExpired = "otp_expired";
    public const string OtpAlreadyUsed = "otp_already_used";

    // One message for every OTP failure, so responses don't reveal which phones or codes exist (ID-02).
    private const string OtpFailureMessage = "That code didn't work. Check the code or request a new one.";

    public static readonly Error InvalidOtp = new(OtpInvalid, OtpFailureMessage, 401);
    public static readonly Error ExpiredOtp = new(OtpExpired, OtpFailureMessage, 401);
    public static readonly Error UsedOtp = new(OtpAlreadyUsed, OtpFailureMessage, 401);
    public static readonly Error RateLimited = new(ErrorCodes.RateLimited, "Too many attempts. Try again later.", 429);
    public static readonly Error ChallengeNotFound = new(ErrorCodes.NotFound, "Sign-in request not found.", 404);
    public static readonly Error ChallengeNotPending =
        new(ErrorCodes.InvalidStateTransition, "This sign-in request can no longer be resent.", 422);
    public static readonly Error SendFailed =
        new(ErrorCodes.DependencyUnavailable, "We couldn't send the code. Try again in a moment.", 503);
    public static readonly Error SessionInvalid = new(ErrorCodes.Unauthenticated, "Please sign in again.", 401);
    public static readonly Error AccountUnavailable = new(ErrorCodes.Forbidden, "This account can't sign in.", 403);

    public static Error Validation(string message) => new(ErrorCodes.ValidationFailed, message, 400);
}
