import { ApiError } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { FactorRefusal } from "@/lib/staff-factor";

// ST-091: what staff are told when the authenticator screens get a no (UX-AD-01). English-first in
// R0, as the rest of the console. TODO(R0, ST-053): console copy through t().

/** Each refusal, said as what to do next. */
export const FACTOR_MESSAGES: Readonly<Record<FactorRefusal, string>> = {
  "signed-out": "Your session has ended. Sign in again.",
  "step-up-required": "Confirm it's you with a new WhatsApp code, then try again.",
  "enrolment-code-invalid":
    "That set-up code isn't valid. It works once, for 24 hours: ask an admin for a new one.",
  "already-enrolled":
    "An authenticator is already set up for this account. " +
    "Enter its code, or ask an admin to reset it.",
  "not-enrolled": "Set up an authenticator app first.",
  "set-up-expired":
    "There's no set-up waiting, or it wasn't finished within 15 minutes. " +
    "Start again with a new set-up code.",
  "code-invalid": "That code isn't right. Check the app and enter the code it shows now.",
  locked:
    "Too many wrong codes. Wait 15 minutes and try again. " +
    "If this keeps happening, ask an admin to reset your authenticator.",
  unavailable: `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`,
};

/** A step-up WhatsApp code that was refused: the wrong number, a wrong code, or too many tries. */
export function stepUpMessage(error: unknown): string {
  if (!(error instanceof ApiError)) return FACTOR_MESSAGES.unavailable;
  if (error.code === "forbidden")
    return "Enter the phone number of the account you signed in with.";
  if (error.code.startsWith("otp_"))
    return "That WhatsApp code didn't work. Check it or ask for a new one.";
  if (error.code === "rate_limited") return "Too many attempts. Try again in a few minutes.";
  if (error.code === "unauthenticated") return FACTOR_MESSAGES["signed-out"];
  return FACTOR_MESSAGES.unavailable;
}
