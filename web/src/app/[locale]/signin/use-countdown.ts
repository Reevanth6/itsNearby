"use client";

import { useCallback, useEffect, useState } from "react";
import type { SignInRequest } from "./sign-in-errors";

/** Whole seconds until a moment (epoch ms), rounded up, or 0 once it has passed. */
function secondsUntilTime(deadlineMs: number): number {
  const remainingMs = deadlineMs - Date.now();
  return remainingMs > 0 ? Math.ceil(remainingMs / 1000) : 0;
}

/**
 * Whole seconds until an API timestamp. Device clocks are network-synced in practice; if one runs
 * fast and a button opens early, the API answers 429 with Retry-After, which is relative.
 */
export function secondsUntil(isoTime: string): number {
  return secondsUntilTime(Date.parse(isoTime));
}

export type Countdown = { seconds: number; start: (seconds: number) => void };

/**
 * Seconds left until a deadline, re-read from the clock every second and whenever the page becomes
 * visible again: phones pause timers while the user reads the message in another app.
 */
export function useCountdown(): Countdown {
  const [deadlineMs, setDeadlineMs] = useState(0);
  const [seconds, setSeconds] = useState(0);
  const isCountingDown = seconds > 0;

  useEffect(() => {
    if (!isCountingDown) return;
    const update = () => setSeconds(secondsUntilTime(deadlineMs));
    const timer = setInterval(update, 1000);
    document.addEventListener("visibilitychange", update);
    return () => {
      clearInterval(timer);
      document.removeEventListener("visibilitychange", update);
    };
  }, [isCountingDown, deadlineMs]);

  const start = useCallback((secondsToWait: number) => {
    setDeadlineMs(Date.now() + secondsToWait * 1000);
    setSeconds(secondsToWait);
  }, []);

  return { seconds, start };
}

/** One countdown per sign-in request: each has its own limit (03 §4.3). */
export function useRequestCountdowns(): Record<SignInRequest, Countdown> {
  return { send: useCountdown(), resend: useCountdown(), verify: useCountdown() };
}
