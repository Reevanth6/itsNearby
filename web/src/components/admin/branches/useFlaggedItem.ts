"use client";

import { useEffect, useRef, useState } from "react";
import { restoreSession, useSession } from "@/lib/auth";
import {
  decide,
  type BranchDecision,
  type BranchOutcome,
  type BranchRefusal,
  type ReviewKind,
} from "@/lib/branch-review-api";
import { randomId } from "@/lib/random-id";

// One flagged branch on its item page (ST-051 slice 5; §26.4, §29, §31): read on its own, then
// decided once.

type Opened = { branchId: string; version: number; idempotencyKey: string };

export type FlaggedItem<T> = {
  session: ReturnType<typeof useSession>;
  loaded: BranchOutcome<T> | null;
  isSending: boolean;
  actionRefusal: BranchRefusal | null;
  /** The decision that was saved; the page then shows the outcome instead of reading again. */
  saved: BranchDecision["decision"] | null;
  reload: () => void;
  send: (item: T, decision: BranchDecision) => Promise<void>;
};

export function useFlaggedItem<T extends { branchId: string; version: number }>(
  kind: ReviewKind,
  branchId: string,
  find: (branchId: string) => Promise<BranchOutcome<T>>,
): FlaggedItem<T> {
  const session = useSession();
  const [loaded, setLoaded] = useState<BranchOutcome<T> | null>(null);
  const [isSending, setIsSending] = useState(false);
  const [actionRefusal, setActionRefusal] = useState<BranchRefusal | null>(null);
  const [saved, setSaved] = useState<BranchDecision["decision"] | null>(null);
  const [reloads, setReloads] = useState(0);
  // F9: one Idempotency-Key per opened version of the item. A retry after "unavailable" sends the
  // same key (the API replays a stored answer); a reload that finds a new version makes a new one.
  const opened = useRef<Opened | null>(null);
  // Which read a decision belongs to: a new read (another branch, a reload) moves it on, so a late
  // answer about the old one can't show "Decision saved" over the new one (CS-40).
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
    void find(branchId).then((next) => {
      if (isCurrent) setLoaded(next);
    });
    return () => {
      isCurrent = false;
      readGeneration.current += 1;
    };
  }, [session.status, branchId, reloads, find]);

  function keyFor(item: T): string {
    const previous = opened.current;
    if (previous?.branchId === item.branchId && previous.version === item.version) {
      return previous.idempotencyKey;
    }
    const idempotencyKey = randomId();
    opened.current = { branchId: item.branchId, version: item.version, idempotencyKey };
    return idempotencyKey;
  }

  async function send(item: T, decision: BranchDecision) {
    const generation = readGeneration.current;
    setIsSending(true);
    setActionRefusal(null);
    const outcome = await decide(kind, item.branchId, item.version, keyFor(item), decision);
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
