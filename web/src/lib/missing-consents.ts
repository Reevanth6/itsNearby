import { useSyncExternalStore } from "react";
import { ApiError } from "@/lib/api-problem";

// BUG-038 (ID-02.0, DEC-006, LEG-04): until a signed-in person accepts the current terms, the API
// refuses every call but the account's own. This notes whom it refused, for the page that asks.

export type MissingConsents = {
  /** Whom the API refused; undefined when nobody, or when they put the question off. */
  userId: string | undefined;
  /** Goes up when the consents come after a read was refused: what is shown must be read again. */
  timesToReadAgain: number;
};

const CONSENT_REQUIRED = "consent_required";

let missing: MissingConsents = { userId: undefined, timesToReadAgain: 0 };
let isReadRefused = false;
/** How often the person answered: they gave them, or put the question off. */
let timesAnswered = 0;
const listeners = new Set<() => void>();

function setMissing(next: MissingConsents): void {
  missing = next;
  listeners.forEach((listener) => listener());
}

/** Makes a signed-in call, and notes a refusal for missing consents before passing it on. */
export async function notingMissingConsents<T>(
  userId: string | undefined,
  isRead: boolean,
  send: () => Promise<T>,
): Promise<T> {
  const answeredBefore = timesAnswered;
  try {
    return await send();
  } catch (error) {
    // Sent before the person's last answer and refused after it: that answer stands.
    if (isConsentRequired(error) && timesAnswered === answeredBefore) {
      // A read that someone before them was refused isn't theirs to read again.
      isReadRefused = isRead || (isReadRefused && missing.userId === userId);
      setMissing({ ...missing, userId });
    }
    throw error;
  }
}

export const isConsentRequired = (error: unknown) =>
  error instanceof ApiError && error.code === CONSENT_REQUIRED;

/**
 * What such a refusal is to a page: no answer yet, so the same try can be made again, and it works
 * once the sheet has its answer (ConsentsSheetHost).
 */
export type ConsentsFirst = { status: "unavailable"; needsConsents: true };
export const CONSENTS_FIRST: ConsentsFirst = { status: "unavailable", needsConsents: true };

export const isConsentsFirst = (refusal: { status: string }) => "needsConsents" in refusal;

/** The person closed the question: it comes back with the next call that is refused. */
export function putOffConsents(): void {
  timesAnswered += 1;
  isReadRefused = false;
  setMissing({ ...missing, userId: undefined });
}

/** The API has them all. */
export function consentsGiven(): void {
  timesAnswered += 1;
  const timesToReadAgain = missing.timesToReadAgain + (isReadRefused ? 1 : 0);
  isReadRefused = false;
  setMissing({ userId: undefined, timesToReadAgain });
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

const getMissing = () => missing;

export function useMissingConsents(): MissingConsents {
  return useSyncExternalStore(subscribe, getMissing, getMissing);
}
