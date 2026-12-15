// Phone numbers on the profile and cards (ST-042 design §4, UX review §13, ADR-12). Only signed-in
// users ever see one; these helpers never store it (S-7) and build links only from a well-formed
// E.164 number (S-3).

const INDIA_PREFIX = "+91";
const E164 = /^\+[1-9]\d{6,14}$/;
const INDIAN_NUMBER = /^\+91(\d{5})(\d{5})$/;

/** Whether a contact value is a number the dialer and WhatsApp links may be built from. */
export function isE164(value: string): boolean {
  return E164.test(value);
}

/** "+919876543210" → "+91 98765 43210"; any other number is shown as the API sent it. */
export function displayPhone(e164: string): string {
  const indian = INDIAN_NUMBER.exec(e164);
  return indian ? `${INDIA_PREFIX} ${indian[1]} ${indian[2]}` : e164;
}

/**
 * The digits as a screen reader should say them, one by one in their groups
 * ("9 8 7 6 5, 4 3 2 1 0"), never as one large number. An Indian number leaves out +91, as people
 * say it.
 */
export function spokenPhone(e164: string): string {
  const indian = INDIAN_NUMBER.exec(e164);
  const groups = indian ? [indian[1], indian[2]] : [e164.replace(/\D/g, "")];
  return groups.map((group) => group.split("").join(" ")).join(", ");
}

/** The dialer link, or null for a value that isn't E.164 (never a value pasted into a URL). */
export function telHref(e164: string): string | null {
  return isE164(e164) ? `tel:${e164}` : null;
}

/**
 * wa.me takes the digits without "+" (S-5: the link reveals only the business's own public number).
 */
export function whatsAppHref(e164: string): string | null {
  return isE164(e164) ? `https://wa.me/${e164.slice(1)}` : null;
}
