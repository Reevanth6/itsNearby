import {
  CONFIRM_AVAILABILITY,
  CONFIRM_DETAILS,
  CONFIRM_PRICE,
  CONFIRM_STOCK,
  IN_PROGRESS_CODE,
  UNMANAGED_CODE,
  type ConfirmBody,
  type OfferRefusal,
} from "@/lib/offers-api";
import { randomId } from "@/lib/random-id";
import type { RentalChange } from "@/lib/rental-availability";

// What a catalog card's write is and what its answer means for the row (ST-053 slice e1; design
// §38.10, D-E4, D-E10, D-E12; security S-75, S-81).

export type ConfirmPart = "price" | "details" | "stock";
export type WritePart = ConfirmPart | "availability" | "publish" | "pause" | "delete";

/**
 * One attempt: the version it was sent at, and for a confirm the exact body and its key. It is
 * kept only until a definite answer, and "Try again" sends it as it was (S-75).
 */
export type Attempt = {
  part: WritePart;
  offer: { id: string; version: number };
  confirm: { body: ConfirmBody; key: string } | null;
};

/** What the row says after a write that didn't do what was asked. */
export type RowNotice =
  | { kind: "retry" }
  | { kind: "wait"; seconds: number | null }
  | { kind: "changed" }
  | { kind: "refused"; reason: "unmanaged" | "other" }
  | { kind: "blocked"; codes: string[] }
  | { kind: "signed-out" };

const CONFIRM_FIELD: Readonly<Record<ConfirmPart, string>> = {
  price: CONFIRM_PRICE,
  details: CONFIRM_DETAILS,
  stock: CONFIRM_STOCK,
};

/** A new attempt, with a new key for a confirm; only STOCK carries a status (ST-060 §7). */
export function attemptOf(
  part: WritePart,
  offer: { id: string; version: number },
  stockStatus?: string,
): Attempt {
  if (part !== "price" && part !== "details" && part !== "stock")
    return { part, offer: { id: offer.id, version: offer.version }, confirm: null };
  return confirmAttemptOf(part, offer, stockStatus);
}

/** What the owner now says of a rental, as API-50.6 takes it, with a new key (ST-111). */
export function availabilityAttemptOf(
  offer: { id: string; version: number },
  change: RentalChange,
): ConfirmAttempt {
  return {
    part: "availability",
    offer: { id: offer.id, version: offer.version },
    confirm: { body: { fields: [CONFIRM_AVAILABILITY], ...change }, key: randomId() },
  };
}

/** A confirm's attempt: its body and a new key. */
export type ConfirmAttempt = Attempt & { confirm: { body: ConfirmBody; key: string } };

export function confirmAttemptOf(
  part: ConfirmPart,
  offer: { id: string; version: number },
  stockStatus?: string,
): ConfirmAttempt {
  const fields = [CONFIRM_FIELD[part]];
  const body: ConfirmBody = part === "stock" ? { fields, stockStatus } : { fields };
  return {
    part,
    offer: { id: offer.id, version: offer.version },
    confirm: { body, key: randomId() },
  };
}

/**
 * S-75: no definite answer (offline, a 5xx, a 429, the same key still running), so the attempt is
 * kept for "Try again"; any other answer drops it.
 */
export function isIndefinite(refusal: OfferRefusal): boolean {
  switch (refusal.status) {
    case "offline":
    case "unavailable":
    case "lookup-down":
    case "rate-limited":
      return true;
    case "refused":
      return refusal.code === IN_PROGRESS_CODE;
    default:
      return false;
  }
}

/** D-E10: after a refusal the row is read again, except when nothing reached the API. */
export function readsAgainAfter(refusal: OfferRefusal): boolean {
  return !isIndefinite(refusal) && refusal.status !== "signed-out";
}

/** The row's words for a refusal; the API's message is never drawn (S-78). */
export function noticeOf(refusal: OfferRefusal): RowNotice {
  switch (refusal.status) {
    case "conflict":
      return { kind: "changed" };
    case "blocked":
      return { kind: "blocked", codes: [...new Set(refusal.fields.map(({ code }) => code))] };
    case "signed-out":
      return { kind: "signed-out" };
    case "rate-limited":
      return { kind: "wait", seconds: refusal.retryAfterSeconds };
    case "refused":
      if (refusal.code === UNMANAGED_CODE) return { kind: "refused", reason: "unmanaged" };
      break;
  }
  if (isIndefinite(refusal)) return { kind: "retry" };
  // A reused key (S-75), a 413, a field error a card can't show: never "saved".
  return { kind: "refused", reason: "other" };
}
