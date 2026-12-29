"use client";

import { useEffect, useRef, useState } from "react";
import { restoreSession, useSession } from "@/lib/auth";
import type { BranchOutcome, BranchRefusal } from "@/lib/branch-review-api";
import type {
  BusinessReview,
  ReviewDecision,
  WaitingItem as WaitingFacts,
} from "@/lib/business-review-api";
import { randomId } from "@/lib/random-id";

// One waiting name or website on its item page (ST-053 slice b0b, §21.3; ST-121): read on its own,
// then decided once, as a flagged branch is (slice 5, useFlaggedItem).

type Opened = { businessId: string; requestedAt: string; idempotencyKey: string };

export type WaitingItemState<T extends WaitingFacts> = {
  session: ReturnType<typeof useSession>;
  loaded: BranchOutcome<T> | null;
  isSending: boolean;
  actionRefusal: BranchRefusal | null;
  /** The decision that was saved; the page then shows the outcome instead of reading again. */
  saved: ReviewDecision["decision"] | null;
  reload: () => void;
  send: (item: T, decision: ReviewDecision) => Promise<void>;
};

export function useWaitingItem<T extends WaitingFacts>(
  businessId: string,
  review: Pick<BusinessReview<T>, "find" | "decide">,
): WaitingItemState<T> {
  const session = useSession();
  const [loaded, setLoaded] = useState<BranchOutcome<T> | null>(null);
  const [isSending, setIsSending] = useState(false);
  const [actionRefusal, setActionRefusal] = useState<BranchRefusal | null>(null);
  const [saved, setSaved] = useState<ReviewDecision["decision"] | null>(null);
  const [reloads, setReloads] = useState(0);
  // The calls in a ref: a page that passes new ones each time it draws must not read again.
  const calls = useRef(review);
  useEffect(() => {
    calls.current = review;
  });
  // One Idempotency-Key per opened request time: a retry after "unavailable" sends the same key
  // (the API replays a stored answer); a reload that finds a new request makes a new one.
  const opened = useRef<Opened | null>(null);
  // Which read a decision belongs to: a new read moves it on, so a late answer about the old one
  // can't show "Decision saved" over the new one (CS-40).
  const readGeneration = useRef(0);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    if (session.status !== "signed-in") return;
    let isCurrent = true;
    setLoaded(null);
    setSaved(null);
    setActionRefusal(null);
    setIsSending(false);
    void calls.current.find(businessId).then((next) => {
      if (isCurrent) setLoaded(next);
    });
    return () => {
      isCurrent = false;
      readGeneration.current += 1;
    };
  }, [session.status, businessId, reloads]);

  function keyFor(item: T): string {
    const previous = opened.current;
    if (previous?.businessId === item.businessId && previous.requestedAt === item.requestedAt) {
      return previous.idempotencyKey;
    }
    const idempotencyKey = randomId();
    opened.current = { businessId: item.businessId, requestedAt: item.requestedAt, idempotencyKey };
    return idempotencyKey;
  }

  async function send(item: T, decision: ReviewDecision) {
    const generation = readGeneration.current;
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await calls.current.decide(item, keyFor(item), decision);
    if (generation !== readGeneration.current) return;
    setIsSending(false);
    if (outcome.status === "refused") setActionRefusal(outcome.refusal);
    else setSaved(decision.decision);
  }

  return {
    session,
    loaded,
    isSending,
    actionRefusal,
    saved,
    reload: () => setReloads((count) => count + 1),
    send,
  };
}
