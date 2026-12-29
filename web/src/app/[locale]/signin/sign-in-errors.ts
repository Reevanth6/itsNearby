import { ApiError } from "@/lib/auth";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import { waitText } from "@/lib/wait-text";

// What the sign-in form shows for each API problem (SCR-MC-18 errors, 03 §4.2 codes).

/** The three requests with their own limits; a 429 holds only the one that got it. */
export type SignInRequest = "send" | "resend" | "verify";

/** The field the API's error is about (WCAG 3.3.1); one about the request itself has none. */
export type InvalidField = "mobile" | "code";

export type Notice = {
  key: CopyKey;
  values?: Record<string, number>;
  tone: "error" | "info";
  field?: InvalidField;
  /** A message that names a wait counts this request's down and goes away at zero. */
  countdown?: SignInRequest;
};

export type ShownNotice = { text: string; tone: Notice["tone"]; field?: InvalidField };

export type Outcome = {
  notice: Notice;
  waitSeconds?: number;
  isWrongCode?: boolean;
  /** The code can no longer be checked or resent: only a new code helps. */
  isSpent?: boolean;
};

/** What a notice says of `field`: shown at the field, not under the button (BUG-050). */
export function saidOf(field: InvalidField, notice: ShownNotice | null): string | undefined {
  return notice?.field === field ? notice.text : undefined;
}

// The API locks a code after the fifth wrong try (ID-02, DB-01.1). It doesn't report the attempts
// left (enumeration safety), so the page counts its own; ST-086 asks whether the API should.
const MAX_ATTEMPTS = 5;
const DEFAULT_WAIT_SECONDS = 60; // a 429 without Retry-After
const LONGEST_WAIT_SECONDS = 86_400; // the longest limit counts a day (DB-01.1)

const errorNotice = (key: CopyKey): Notice => ({ key, tone: "error" });

export const fieldError = (
  field: InvalidField,
  key: CopyKey,
  values?: Record<string, number>,
): Notice => ({ key, values, tone: "error", field });

/** The notice in the page language; a countdown notice reads its live wait and is gone at zero. */
export function noticeToShow(
  notice: Notice | null,
  locale: Locale,
  secondsLeft: (request: SignInRequest) => number,
): ShownNotice | null {
  if (!notice) return null;
  const text = t(locale, notice.key);
  const { tone, field } = notice;
  if (!notice.countdown) return { text: format(text, notice.values ?? {}), tone, field };
  const seconds = secondsLeft(notice.countdown);
  if (seconds <= 0) return null;
  return { text: format(text, { seconds, time: waitText(seconds, locale) }), tone };
}

export function explain(problem: unknown, request: SignInRequest, wrongCodeCount: number): Outcome {
  const apiError = problem instanceof ApiError ? problem : new ApiError(0, "unknown", null);
  switch (apiError.code) {
    case "rate_limited":
      return held(
        "err.OTP_RATE_LIMITED",
        request,
        apiError.retryAfterSeconds ?? DEFAULT_WAIT_SECONDS,
      );
    case "dependency_unavailable":
      // DEC-005: with a wait, codes to this number are paused; without one, one code didn't go out.
      return apiError.retryAfterSeconds
        ? held("err.OTP_PAUSED", request, apiError.retryAfterSeconds)
        : { notice: errorNotice("err.OTP_DELIVERY_FAILED") };
    case "validation_failed":
      return {
        notice:
          request === "send"
            ? fieldError("mobile", "signin.phone.invalid")
            : fieldError("code", "signin.code.invalidFormat"),
      };
    case "otp_invalid":
      return wrongCode(MAX_ATTEMPTS - wrongCodeCount - 1);
    case "otp_expired":
    case "otp_already_used":
    case "not_found":
    case "invalid_state_transition":
      return { notice: errorNotice("err.OTP_EXPIRED"), isSpent: true };
    case "forbidden":
      return { notice: errorNotice("err.ACCOUNT_UNAVAILABLE") };
    case "network":
      return { notice: errorNotice("err.NETWORK") };
    default:
      return { notice: errorNotice("err.GENERIC") };
  }
}

/** A request the API told to wait, and the message that counts the wait down. */
const held = (key: CopyKey, request: SignInRequest, seconds: number): Outcome => ({
  notice: { key, tone: "error", countdown: request },
  waitSeconds: Math.min(seconds, LONGEST_WAIT_SECONDS),
});

function wrongCode(attemptsLeft: number): Outcome {
  if (attemptsLeft <= 0)
    return { notice: errorNotice("err.OTP_ATTEMPTS_USED"), isWrongCode: true, isSpent: true };
  const notice =
    attemptsLeft === 1
      ? fieldError("code", "err.OTP_INVALID_ONE")
      : fieldError("code", "err.OTP_INVALID", { n: attemptsLeft });
  return { notice, isWrongCode: true };
}
