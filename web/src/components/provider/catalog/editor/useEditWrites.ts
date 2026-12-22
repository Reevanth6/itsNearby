"use client";

import { useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  changeOfferStatus,
  confirmOffer,
  readOffer,
  updateOffer,
  type OfferOutcome,
  type ProviderOffer,
  type Written,
} from "@/lib/offers-api";
import { useCallGuard } from "../../use-call-guard";
import {
  confirmAttemptOf,
  isIndefinite,
  type ConfirmAttempt,
  type ConfirmPart,
} from "../catalog-writes";

// The edit page's calls (ST-053 slice e3a; design §43.11 items 10, 11 and 14; D-E3-5, D-E3-6,
// S-75, S-107): API-50.5's PATCH and re-read, API-50.6's confirm and API-50.8's publish, one at a
// time, each under the page's guard. A press while one is out is ignored (null). A confirm with no
// answer keeps its body and key, and sends them again only at the version it was sent at (e1's
// rule): any other answer, or a newer version, drops it.

/** What is out: the page's one sending flag (S-105). */
export type Sending = "save" | "publish" | "read" | ConfirmPart | null;

type At = { id: string; version: number };

export function useEditWrites() {
  const takeGuard = useCallGuard();
  const isOut = useRef(false);
  const heldConfirm = useRef<ConfirmAttempt | null>(null);
  const [sending, setSending] = useState<Sending>(null);

  async function once<T>(
    what: Exclude<Sending, null>,
    call: (guard: CallGuard) => Promise<OfferOutcome<T>>,
  ): Promise<OfferOutcome<T> | null> {
    if (isOut.current) return null;
    isOut.current = true;
    setSending(what);
    try {
      return await call(takeGuard());
    } catch {
      // Each call answers every failure as an outcome; anything else had no answer.
      return { status: "unavailable" };
    } finally {
      isOut.current = false;
      setSending(null);
    }
  }

  /** "Still correct": the held attempt again at its own version, else a new one with a new key. */
  const confirm = async (part: ConfirmPart, offer: At, stockStatus?: string) => {
    if (isOut.current) return null;
    const held = heldConfirm.current;
    const isSame = held?.part === part && held.offer.version === offer.version;
    const attempt = isSame ? held : confirmAttemptOf(part, offer, stockStatus);
    heldConfirm.current = attempt;
    const { body, key } = attempt.confirm;
    return once<Written>(part, async (guard) => {
      const outcome = await confirmOffer(attempt.offer, body, key, guard);
      if (outcome.status === "found" || !isIndefinite(outcome)) heldConfirm.current = null;
      return outcome;
    });
  };

  return {
    sending,
    isOut: () => isOut.current,
    read: (offerId: string) => once<ProviderOffer>("read", (guard) => readOffer(offerId, guard)),
    save: (offer: At, body: Readonly<Record<string, unknown>>) =>
      once<Written>("save", (guard) => updateOffer(offer, { ...body }, guard)),
    publish: (offer: At) =>
      once<ProviderOffer>("publish", (guard) => changeOfferStatus(offer, "publish", guard)),
    confirm,
  };
}

export type EditWrites = ReturnType<typeof useEditWrites>;
