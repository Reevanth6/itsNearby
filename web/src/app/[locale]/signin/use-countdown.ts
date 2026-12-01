"use client";

import { useEffect, useState } from "react";

/** Whole seconds until an API timestamp (rounded up), or 0 once it has passed. */
export function secondsUntil(isoTime: string): number {
  // Device clocks are network-synced in practice. If one runs fast and a button opens early, the API answers
  // 429 with Retry-After, which is relative and so immune to clock skew.
  const remainingMs = Date.parse(isoTime) - Date.now();
  return remainingMs > 0 ? Math.ceil(remainingMs / 1000) : 0;
}

export type Countdown = { seconds: number; start: (seconds: number) => void };

/** A seconds counter that ticks down once a second and stops at zero. */
export function useCountdown(): Countdown {
  const [seconds, setSeconds] = useState(0);
  const isCountingDown = seconds > 0;

  useEffect(() => {
    if (!isCountingDown) return;
    const timer = setInterval(() => setSeconds((left) => Math.max(0, left - 1)), 1000);
    return () => clearInterval(timer);
  }, [isCountingDown]);

  return { seconds, start: setSeconds };
}
