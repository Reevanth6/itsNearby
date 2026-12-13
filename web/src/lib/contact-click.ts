import { apiBaseUrl } from "@/lib/api";
import { currentAccessToken } from "@/lib/auth";

// ST-042 (design §4, ENG-04, API-21.6): a signed-in user's tap on Call, WhatsApp or Directions is
// counted with POST /v1/events/contact-click. Fire and forget: the post goes with the token held
// now (never a refresh first), keepalive so the dialer's navigation doesn't cancel it, and a
// failure is ignored. A lost click is acceptable; a delayed dialer is not (architect review §11).

export type ContactKind = "CALL" | "WHATSAPP" | "DIRECTIONS";
export type ClickResultKind = "EXACT_OFFER" | "PROVIDER" | "POTENTIAL_SELLER";

/** Where a result card's tap came from; the profile sends none. */
export type ClickPlacement = { resultKind: ClickResultKind; rankPosition: number };

/**
 * The per-tab id the API groups clicks by (S-6): random, in sessionStorage, nothing else stored
 * with it.
 */
export const ANON_SESSION_KEY = "itsnearby.anonSessionId";

/** The id when sessionStorage is refused (private modes, storage off): this page load only. */
let memoryId: string | undefined;

const UUID_D = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

export function sendContactClick(
  branchId: string,
  kind: ContactKind,
  placement?: ClickPlacement,
): void {
  const token = currentAccessToken();
  // Guests and expired tokens send nothing; the tap after sign-in is counted.
  if (token === null) return;
  try {
    const body = { branchId, kind, anonSessionId: anonSessionId(), ...placement };
    fetch(`${apiBaseUrl()}/v1/events/contact-click`, {
      method: "POST",
      keepalive: true,
      headers: { "Content-Type": "application/json", Authorization: `Bearer ${token}` },
      body: JSON.stringify(body),
    }).catch(() => undefined);
  } catch {
    // A fetch that throws at once (a browser refusing keepalive) or a browser without crypto for
    // the session id must not stop the call either.
  }
}

/** This tab's id: the stored one, or a new one (kept in memory only when storage is refused). */
export function anonSessionId(): string {
  try {
    const stored = sessionStorage.getItem(ANON_SESSION_KEY);
    if (stored !== null && UUID_D.test(stored)) return stored;
    const created = newUuid();
    sessionStorage.setItem(ANON_SESSION_KEY, created);
    return created;
  } catch {
    return (memoryId ??= newUuid());
  }
}

/**
 * A version 4 uuid in the API's "D" form. crypto.randomUUID needs a secure context and Safari 15.4,
 * so it falls back to random bytes with the version and variant bits set.
 */
export function newUuid(): string {
  if (typeof crypto.randomUUID === "function") return crypto.randomUUID();
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("");
  const groups = [
    hex.slice(0, 8),
    hex.slice(8, 12),
    hex.slice(12, 16),
    hex.slice(16, 20),
    hex.slice(20),
  ];
  return groups.join("-");
}
