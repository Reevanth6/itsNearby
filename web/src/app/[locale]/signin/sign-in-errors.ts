import { ApiError } from "@/lib/auth";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";

// What the sign-in form shows for each API problem (SCR-MC-18 errors, 03 §4.2 codes).

/** The three requests with their own limits; a 429 holds only the one that got it. */
export type Action = "send" | "resend" | "verify";

export type Notice = {
  key: CopyKey;
  values?: Record<string, number>;
  tone: "error" | "info";
  /** A rate-limit message counts down this action's wait and goes away at zero. */
  countdown?: Action;
};

export type Outcome = {
  notice: Notice;
  waitSeconds?: number;
  isWrongCode?: boolean;
  /** The code can no longer be checked or resent: only a new code helps. */
  isSpent?: boolean;
};

// The API locks a code after the fifth wrong try (ID-02, DB-01.1). It doesn't report the attempts left
// (enumeration safety), so the page counts its own wrong tries; ST-086 asks whether the API should expose them.
const MAX_ATTEMPTS = 5;
const DEFAULT_WAIT_SECONDS = 60; // a 429 without Retry-After

export const errorNotice = (key: CopyKey, values?: Record<string, number>): Notice => ({
  key,
  values,
  tone: "error",
});

/** The notice's text in the page language; a countdown notice reads its live wait and is gone at zero. */
export function noticeToShow(
  notice: Notice | null,
  locale: Locale,
  secondsLeft: (action: Action) => number,
): { text: string; tone: Notice["tone"] } | null {
  if (!notice) return null;
  const text = t(locale, notice.key);
  if (!notice.countdown) return { text: format(text, notice.values ?? {}), tone: notice.tone };
  const seconds = secondsLeft(notice.countdown);
  return seconds > 0 ? { text: format(text, { seconds }), tone: notice.tone } : null;
}

export function explain(problem: unknown, action: Action, wrongCodes: number): Outcome {
  const apiError = problem instanceof ApiError ? problem : new ApiError(0, "unknown", null);
  switch (apiError.code) {
    case "rate_limited":
      return {
        notice: { key: "err.OTP_RATE_LIMITED", tone: "error", countdown: action },
        waitSeconds: apiError.retryAfterSeconds ?? DEFAULT_WAIT_SECONDS,
      };
    case "dependency_unavailable":
      return { notice: errorNotice("err.OTP_DELIVERY_FAILED") };
    case "validation_failed":
      return {
        notice: errorNotice(
          action === "send" ? "signin.phone.invalid" : "signin.code.invalidFormat",
        ),
      };
    case "otp_invalid":
      return wrongCode(MAX_ATTEMPTS - wrongCodes - 1);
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

function wrongCode(attemptsLeft: number): Outcome {
  if (attemptsLeft <= 0)
    return { notice: errorNotice("err.OTP_ATTEMPTS_USED"), isWrongCode: true, isSpent: true };
  const notice =
    attemptsLeft === 1
      ? errorNotice("err.OTP_INVALID_ONE")
      : errorNotice("err.OTP_INVALID", { n: attemptsLeft });
  return { notice, isWrongCode: true };
}
