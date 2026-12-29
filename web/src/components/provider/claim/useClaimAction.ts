"use client";

import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import type { Claim, ClaimsOutcome, ClaimsRefusal } from "@/lib/claims-api";
import { randomId } from "@/lib/random-id";
import { useCallGuard } from "../use-call-guard";

// A claim action's sending state (ST-053 slice f; design §27.3, §28.2 S-38): one at a time, its
// refusal kept for the form to explain, and an answer that comes back after the view went (a
// sign-out, another person, another claim) dropped, so it never shows on the next person's page.

const nothing = () => {};

/** `onRefused` hears why it wasn't done once the form can be typed in again. */
export function useClaimAction<T = Claim>(
  onActed: (next: T) => void,
  onRefused: (refusal: ClaimsRefusal) => void = nothing,
) {
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<ClaimsRefusal | null>(null);
  const isMounted = useRef(true);
  // A ref, not the state: two calls before the next render must still see the first one.
  const isRunning = useRef(false);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  const guard = useCallGuard();
  /** Sends once at a time; true when the action was done, so a sheet can close on that alone. */
  const run = async (call: (guard: CallGuard) => Promise<ClaimsOutcome<T>>): Promise<boolean> => {
    if (isRunning.current) return false;
    isRunning.current = true;
    setIsSending(true);
    setRefusal(null);
    const outcome = await call(guard());
    isRunning.current = false;
    if (!isMounted.current) return false;
    setIsSending(false);
    if (outcome.status === "found") {
      onActed(outcome.value);
      return true;
    }
    setRefusal(outcome);
    onRefused(outcome);
    return false;
  };
  return { isSending, refusal, run, clear: () => setRefusal(null) };
}

/**
 * One Idempotency-Key per attempt (§27.3): every retry of the same content sends the same key, so
 * a lost answer is never a second action; changed content is a new attempt with a new key.
 */
export function useAttemptKey(content: string): string {
  const [attempt, setAttempt] = useState(() => ({ content, key: randomId() }));
  // Intentional: React's "state from the previous render" pattern. New content sets the next key
  // during render, so the key sent is never the old content's; one re-render per changed content.
  if (attempt.content === content) return attempt.key;
  const next = { content, key: randomId() };
  setAttempt(next);
  return next.key;
}
