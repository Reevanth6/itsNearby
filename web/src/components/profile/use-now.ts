"use client";

import { useEffect, useState } from "react";

/**
 * How often the profile's "now" lines are re-read: open now and live status change by the minute.
 */
export const NOW_REFRESH_MS = 60_000;

/**
 * The current moment in the browser, re-read every minute and when the page becomes visible again
 * (phones pause timers). Null until mounted, so the server and the first client render agree and
 * the line shows nothing rather than a wrong state (UX review §13).
 */
export function useNow(): Date | null {
  const [now, setNow] = useState<Date | null>(null);

  useEffect(() => {
    const update = () => setNow(new Date());
    const first = setTimeout(update, 0);
    const timer = setInterval(update, NOW_REFRESH_MS);
    document.addEventListener("visibilitychange", update);
    return () => {
      clearTimeout(first);
      clearInterval(timer);
      document.removeEventListener("visibilitychange", update);
    };
  }, []);

  return now;
}
