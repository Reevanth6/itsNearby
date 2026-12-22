"use client";

import { useEffect, useRef, useState } from "react";
import { createOffer, type OfferRefusal, type Written } from "@/lib/offers-api";
import { randomId } from "@/lib/random-id";
import { useCallGuard } from "../../use-call-guard";
import { isIndefinite } from "../catalog-writes";

// API-50.4 from the editor (ST-053 slice e2; design §41.10 "Saving", D-E2-5, S-75, S-94,
// E2-UX3): the body is built once on Save, frozen, and kept with its key until a definite answer.
// A 2xx (a replay too), every 4xx, a 401 and `idempotency_key_reused` drop both; no answer
// (offline, a 5xx, a 429, `idempotency_in_progress`) keeps them, and "Try again" sends exactly the
// same, after a 429's Retry-After. Nothing is sent while a send is under way.

export type SaveAnswer =
  | { kind: "saved"; written: Written }
  /** A definite refusal; `isRetry` when it answers "Try again" (a 409 then most likely landed). */
  | { kind: "refused"; refusal: OfferRefusal; isRetry: boolean }
  /** No answer: the attempt is held for "Try again" or "Discard". */
  | { kind: "unknown" }
  /** Nothing was sent: another send is under way, or there is nothing held to try again. */
  | { kind: "ignored" };

export type CreateState = {
  isSending: boolean;
  /**
   * An attempt with no answer yet; `waitSeconds` is a 429's Retry-After, while it hasn't passed
   * (null: Try again may go now).
   */
  held: { waitSeconds: number | null } | null;
};

type Attempt = { key: string; body: Readonly<Record<string, unknown>> };

const IDLE: CreateState = { isSending: false, held: null };

export function useCreateOffer() {
  const takeGuard = useCallGuard();
  const attempt = useRef<Attempt | null>(null);
  const isSending = useRef(false);
  const waitTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const [state, setState] = useState<CreateState>(IDLE);

  const stopWaiting = () => {
    if (waitTimer.current !== null) clearTimeout(waitTimer.current);
    waitTimer.current = null;
  };
  useEffect(() => stopWaiting, []);

  const send = async (current: Attempt, isRetry: boolean): Promise<SaveAnswer> => {
    isSending.current = true;
    setState((now) => ({ ...now, isSending: true }));
    let outcome: Awaited<ReturnType<typeof createOffer>>;
    try {
      outcome = await createOffer(current.body, current.key, takeGuard());
    } catch {
      // `createOffer` answers every failure as an outcome; anything else had no answer.
      outcome = { status: "unavailable" };
    } finally {
      isSending.current = false;
    }
    if (outcome.status !== "found" && isIndefinite(outcome)) {
      hold(outcome.status === "rate-limited" ? outcome.retryAfterSeconds : null);
      return { kind: "unknown" };
    }
    attempt.current = null;
    setState(IDLE);
    return outcome.status === "found"
      ? { kind: "saved", written: outcome.value }
      : { kind: "refused", refusal: outcome, isRetry };
  };

  const hold = (retryAfterSeconds: number | null) => {
    stopWaiting();
    const waitSeconds =
      retryAfterSeconds !== null && retryAfterSeconds > 0 ? retryAfterSeconds : null;
    setState({ isSending: false, held: { waitSeconds } });
    if (waitSeconds === null) return;
    waitTimer.current = setTimeout(() => {
      waitTimer.current = null;
      // Discard stops this timer, so an attempt is still held when it fires.
      setState({ isSending: false, held: { waitSeconds: null } });
    }, waitSeconds * 1000);
  };

  /** Save: a new key for this body, unless an attempt is still held or under way. */
  const save = async (body: Readonly<Record<string, unknown>>): Promise<SaveAnswer> => {
    if (isSending.current || attempt.current !== null) return { kind: "ignored" };
    attempt.current = { key: randomId(), body };
    return send(attempt.current, false);
  };

  const tryAgain = async (): Promise<SaveAnswer> => {
    const held = attempt.current;
    if (isSending.current || held === null || waitTimer.current !== null)
      return { kind: "ignored" };
    return send(held, true);
  };

  /** "Discard": the held body and key are dropped; the page leaves. */
  const discard = () => {
    if (isSending.current) return;
    stopWaiting();
    attempt.current = null;
    setState(IDLE);
  };

  return { state, save, tryAgain, discard };
}
