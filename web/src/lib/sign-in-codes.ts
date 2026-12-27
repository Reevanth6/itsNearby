import { call } from "@/lib/api-call";
import { deviceId } from "@/lib/auth-storage";
import type { Locale } from "@/lib/i18n";

/** API-10.1: `resendAvailableAt` is the API's resend wait (OD-05 config); never copied here. */
export type Challenge = { challengeId: string; maskedPhone: string; resendAvailableAt: string };

/** API-10.1: send a sign-in code to +91 and the 10 digits. */
export async function startChallenge(mobile: string, locale: Locale): Promise<Challenge> {
  const response = await call("/v1/auth/otp/challenges", {
    body: { phone: `+91${mobile}`, purpose: "LOGIN", locale },
    headers: { "X-Device-Id": deviceId() },
  });
  return (await response.json()) as Challenge;
}

/**
 * API-10.2: send the same challenge's code again (the API picks the message language from
 * Accept-Language).
 */
export async function resendChallenge(
  challengeId: string,
  locale: Locale,
): Promise<{ resendAvailableAt: string }> {
  const response = await call(`/v1/auth/otp/challenges/${encodeURIComponent(challengeId)}/resend`, {
    headers: { "Accept-Language": locale },
  });
  return (await response.json()) as { resendAvailableAt: string };
}
