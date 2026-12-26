import { deviceHeader, sendWithSession, type Challenge } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";

// Step-up (API-10.6): a code to the signed-in person's own phone before something that matters.
// Split out of auth.ts (CS-10).

/** What a code is asked for; it unlocks that and nothing else (ST-115, security review S-7). */
export type StepUpPurpose = "ADMIN_ACTION" | "DATA_EXPORT" | "ACCOUNT_DELETION";

/**
 * API-10.1 with STEP_UP. Without `mobile` the code goes to the account's own phone, so a page never
 * has to ask for a number it can't show; with one (+91 and the 10 digits) it must be that phone.
 */
export async function startStepUp(
  purpose: StepUpPurpose,
  locale: Locale,
  mobile?: string,
): Promise<Challenge> {
  const phone = mobile === undefined ? {} : { phone: `+91${mobile}` };
  const response = await sendWithSession(
    "/v1/auth/otp/challenges",
    "POST",
    { ...phone, purpose: "STEP_UP", stepUpPurpose: purpose, locale },
    deviceHeader(),
  );
  return (await response.json()) as Challenge;
}

/** API-10.6: the code confirms it's them; the token goes with one action, within minutes. */
export async function grantStepUp(
  challengeId: string,
  code: string,
  purpose: StepUpPurpose,
): Promise<string> {
  const response = await sendWithSession("/v1/auth/step-up", "POST", {
    challengeId,
    code,
    purpose,
  });
  const { stepUpToken } = (await response.json()) as { stepUpToken: string };
  return stepUpToken;
}
