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
    /// <summary>DEC-005's pause of a phone, or the day's codes are used up (ST-094); with Retry-After.</summary>
    public static readonly Error SendPaused =
        new(ErrorCodes.DependencyUnavailable, "We can't send codes right now. Try again later.", 503);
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

    /// <summary>ST-115: the platform always has an admin; `staff-role grant` makes another first.</summary>
    public static readonly Error LastPlatformAdmin = new("last_platform_admin",
        "You are the only platform admin. Make someone else one before you delete your account.", 409);

    public static readonly Error AccountUnavailable = new(ErrorCodes.Forbidden, "This account can't sign in.", 403);
    /// <summary>DEC-020: an admin endpoint for a caller without the staff role it needs (03 §4.15).</summary>
    public static readonly Error StaffRoleRequired =
        new(ErrorCodes.Forbidden, "You don't have access to this part of the admin console.", 403);

    /// <summary>ST-091: the staff policy's answer until this session is verified with TOTP (design §5).</summary>
    public static readonly Error StaffFactorRequired =
        new(StaffFactorRequiredCode, "Enter the code from your authenticator app to continue.", 403);

    public static readonly Error StaffFactorNotEnrolled =
        new("staff_factor_not_enrolled", "Set up an authenticator app first.", 409);

    public static readonly Error StaffFactorActive =
        new("staff_factor_active", "An authenticator is already set up for this account.", 409);

    public static readonly Error StaffFactorNotPending =
        new(ErrorCodes.NotFound, "No authenticator set-up is waiting. Start again.", 404);

    public static readonly Error EnrolmentCodeInvalid =
        new("enrolment_code_invalid", "That set-up code isn't valid. Ask an admin for a new one.", 403);

    public static readonly Error TotpInvalid = new("totp_invalid", "That code isn't right.", 401);

    public static readonly Error TotpLocked =
        new("totp_locked", "Too many wrong codes. Try again later, or ask an admin to reset it.", 429);

    /// <summary>ST-081 (API-90.15): the staff pages of a person.</summary>
    public static readonly Error InvalidLookupPhone =
        new(ErrorCodes.ValidationFailed, "Enter a 10-digit Indian mobile number.", 400)
        {
            Errors = [new FieldError("phone", "invalid", "Enter a 10-digit Indian mobile number.")]
        };

    public static readonly Error UserNotFound = new(ErrorCodes.NotFound, "No such person.", 404);

    public static readonly Error UserConflictOfInterest = new("conflict_of_interest",
        "This is you, another platform admin, or someone you share a business with, so another admin must do this.",
        403);

    public static readonly Error UserNotActive =
        new(ErrorCodes.InvalidStateTransition, "Only an active account can be locked.", 422);

    public static readonly Error UserNotLocked =
        new(ErrorCodes.InvalidStateTransition, "This account isn't locked.", 422);

    /// <summary>The staff console matches on it (<c>enforcement-api.ts</c>).</summary>
    public const string ProofsRequiredCode = "proofs_required";

    /// <summary>DEC-109: this account was locked because someone else was using it.</summary>
    public static readonly Error OwnershipProofsRequired = new(ProofsRequiredCode,
        "Someone else was using this account. Unlock it with two proofs of its owner, or as a mistaken lock.", 409);

    public const string StaffFactorRequiredCode = "staff_factor_required";

    public static Error Validation(string message) => new(ErrorCodes.ValidationFailed, message, 400);
}
