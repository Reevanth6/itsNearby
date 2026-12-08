using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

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
    /// <summary>DEC-005: the client shows "SMS isn't working right now, try again later".</summary>
    public static readonly Error SendPaused =
        new(ErrorCodes.DependencyUnavailable, "SMS isn't working right now. Try again later.", 503);
    /// <summary>03 §4.2: the action needs a fresh step-up grant (X-Step-Up-Token).</summary>
    public static readonly Error StepUpRequired =
        new(ErrorCodes.StepUpRequired, "Confirm it's you with a new code first.", 403);
    /// <summary>
    /// DEC-006 consent gate: the app shows the consent screen (GET /v1/me/consents lists what is missing).
    /// </summary>
    public static readonly Error ConsentRequired =
        new(ErrorCodes.ConsentRequired,
            "Accept the Terms and Privacy Notice and confirm you are 18 or older first.", 403);
    public static readonly Error StepUpPhoneMismatch =
        new(ErrorCodes.Forbidden, "Confirmation codes go only to your account's phone.", 403);
    public static readonly Error SessionInvalid = new(ErrorCodes.Unauthenticated, "Please sign in again.", 401);
    public static readonly Error SessionNotFound = new(ErrorCodes.NotFound, "Session not found.", 404);
    /// <summary>DEC-009: the refresh cookie is usable only from an allowed web origin (CSRF).</summary>
    public static readonly Error CookieRefreshForbidden =
        new(ErrorCodes.Forbidden, "This site can't refresh the session.", 403);
    public static readonly Error ExportNotFound = new(ErrorCodes.NotFound, "Export not found.", 404);
    /// <summary>DEC-008: the worker prepares the file within minutes; the app retries.</summary>
    public static readonly Error ExportNotReady =
        new(ErrorCodes.Conflict, "Your export is still being prepared. Try again in a few minutes.", 409);
    public static readonly Error AccountUnavailable = new(ErrorCodes.Forbidden, "This account can't sign in.", 403);
    /// <summary>DEC-020: an admin endpoint for a caller without the staff role it needs (03 §4.15).</summary>
    public static readonly Error StaffRoleRequired =
        new(ErrorCodes.Forbidden, "You don't have access to this part of the admin console.", 403);

    public static Error Validation(string message) => new(ErrorCodes.ValidationFailed, message, 400);
}
