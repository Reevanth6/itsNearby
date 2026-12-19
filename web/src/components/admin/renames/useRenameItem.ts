"use client";

import { useEffect, useRef, useState } from "react";
import { restoreSession, useSession } from "@/lib/auth";
import type { BranchOutcome, BranchRefusal } from "@/lib/branch-review-api";
import {
  decideRename,
  findRename,
  type RenameDecision,
  type RenameItem,
} from "@/lib/business-rename-api";
import { randomId } from "@/lib/random-id";

// One waiting rename on its item page (ST-053 slice b0b, §21.3): read on its own, then decided
// once, as a flagged branch is (slice 5, useFlaggedItem).

type Opened = { businessId: string; requestedAt: string; idempotencyKey: string };

export type RenameItemState = {
  session: ReturnType<typeof useSession>;
  loaded: BranchOutcome<RenameItem> | null;
  isSending: boolean;
  actionRefusal: BranchRefusal | null;
  /** The decision that was saved; the page then shows the outcome instead of reading again. */
  saved: RenameDecision["decision"] | null;
  reload: () => void;
  send: (item: RenameItem, decision: RenameDecision) => Promise<void>;
};

export function useRenameItem(businessId: string): RenameItemState {
  const session = useSession();
  const [loaded, setLoaded] = useState<BranchOutcome<RenameItem> | null>(null);
  const [isSending, setIsSending] = useState(false);
  const [actionRefusal, setActionRefusal] = useState<BranchRefusal | null>(null);
  const [saved, setSaved] = useState<RenameDecision["decision"] | null>(null);
  const [reloads, setReloads] = useState(0);
  // One Idempotency-Key per opened request time: a retry after "unavailable" sends the same key
  // (the API replays a stored answer); a reload that finds a new rename makes a new one.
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
    void findRename(businessId).then((next) => {
      if (isCurrent) setLoaded(next);
    });
    return () => {
      isCurrent = false;
      readGeneration.current += 1;
    };
  }, [session.status, businessId, reloads]);

  function keyFor(item: RenameItem): string {
    const previous = opened.current;
    if (previous?.businessId === item.businessId && previous.requestedAt === item.requestedAt) {
      return previous.idempotencyKey;
    }
    const idempotencyKey = randomId();
    opened.current = { businessId: item.businessId, requestedAt: item.requestedAt, idempotencyKey };
    return idempotencyKey;
  }

  async function send(item: RenameItem, decision: RenameDecision) {
    const generation = readGeneration.current;
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await decideRename(item, keyFor(item), decision);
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
