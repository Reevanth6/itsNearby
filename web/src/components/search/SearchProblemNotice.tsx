"use client";

import { useEffect, useState } from "react";
import { format, t, type Locale } from "@/lib/i18n";
import type { SearchProblem } from "@/lib/search-run";

type NoticeProps = { locale: Locale; problem: SearchProblem; onRetry: () => void };

/**
 * Why results didn't load, and Try again: enabled once a refused search's wait is over (DEC-025
 * item 2, UX-ST-07). The page never tries again by itself, and never says "no results" for it.
 * Screen readers are told of the problem and of the end of the wait, not of every second.
 */
export function SearchProblemNotice({ locale, problem, onRetry }: NoticeProps) {
  const secondsLeft = useSecondsUntil(problem.status === "failed" ? 0 : problem.retryAt);

  return (
    <div className="notice">
      <p role="alert">{messageOf(locale, problem, secondsLeft > 0)}</p>
      {problem.status === "rateLimited" && secondsLeft > 0 && (
        <p>{format(t(locale, "results.tryAgainIn"), { time: minutesAndSeconds(secondsLeft) })}</p>
      )}
      <button type="button" disabled={secondsLeft > 0} onClick={onRetry}>
        {t(locale, "results.retry")}
      </button>
      {problem.status === "failed" && problem.correlationId !== null && (
        <details>
          <summary>{t(locale, "results.details")}</summary>
          <p>{format(t(locale, "results.reference"), { id: problem.correlationId })}</p>
        </details>
      )}
    </div>
  );
}

function messageOf(locale: Locale, problem: SearchProblem, isWaiting: boolean): string {
  switch (problem.status) {
    case "failed":
      return t(locale, "results.failed");
    case "busy":
      return t(locale, isWaiting ? "results.busy" : "results.busyOver");
    case "rateLimited":
      return t(locale, isWaiting ? "results.rateLimited" : "results.rateLimitOver");
  }
}

function minutesAndSeconds(seconds: number): string {
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
}

/** Whole seconds until `deadline` (ms), read from the clock every second; 0 once it has passed. */
function useSecondsUntil(deadline: number): number {
  const secondsNow = () => Math.max(0, Math.ceil((deadline - Date.now()) / 1_000));
  const [, setTick] = useState(0);
  const secondsLeft = secondsNow();
  const isWaiting = secondsLeft > 0;

  useEffect(() => {
    if (!isWaiting) return;
    const timer = setInterval(() => setTick((tick) => tick + 1), 1_000);
    return () => clearInterval(timer);
  }, [isWaiting, deadline]);

  return secondsLeft;
}
