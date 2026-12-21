"use client";

import { useEffect, useRef, useState } from "react";
import type { BranchSchedule } from "@/lib/branch-hours-api";

// The live-status page's clock (ST-053 slice d; design §36.8 item 8; UX M7; architect D-A8): the
// time the end times are worked out from, the moment the status runs out, and whether the device
// is online. A status read back is re-read when the page comes back into view, as it may have
// changed on another device meanwhile.

const TICK_MS = 60_000;

type Answered = { tag: string; endsAt: number };

export type LiveClock = {
  now: number;
  /** When the shown status runs out on this clock, or undefined when there is none to time. */
  expiry: number | undefined;
  isOnline: boolean;
  /** A set was answered: its end is timed from the answer's arrival, as this clock may be off. */
  answered: (tag: string, lengthMs: number) => void;
};

export function useLiveClock(schedule: BranchSchedule, reload: () => void): LiveClock {
  const [now, setNow] = useState(() => Date.now());
  const [isOnline, setIsOnline] = useState(() => navigator.onLine);
  const [answer, setAnswer] = useState<Answered | null>(null);
  // The latest reload, so the listeners are added once rather than on every render.
  const reloadLatest = useRef(reload);
  useEffect(() => {
    reloadLatest.current = reload;
  });
  const { liveStatus, liveStatusTag } = schedule;
  // D-A8: a set's own answer is timed from its arrival; a status read back, by its expiresAt.
  const expiry =
    liveStatus === null
      ? undefined
      : answer?.tag === liveStatusTag
        ? answer.endsAt
        : Date.parse(liveStatus.expiresAt);
  useEffect(() => {
    const tick = window.setInterval(() => setNow(Date.now()), TICK_MS);
    return () => window.clearInterval(tick);
  }, []);
  useEffect(() => {
    if (expiry === undefined || expiry <= Date.now()) return;
    // M7: the line turns to "not recently confirmed" when the status runs out, not a minute late.
    const timer = window.setTimeout(() => setNow(Date.now()), expiry - Date.now());
    return () => window.clearTimeout(timer);
  }, [expiry]);
  useEffect(() => {
    const onShown = () => {
      if (document.visibilityState !== "visible") return;
      setNow(Date.now());
      reloadLatest.current();
    };
    const onOnline = () => setIsOnline(true);
    const onOffline = () => setIsOnline(false);
    window.addEventListener("focus", onShown);
    document.addEventListener("visibilitychange", onShown);
    window.addEventListener("online", onOnline);
    window.addEventListener("offline", onOffline);
    return () => {
      window.removeEventListener("focus", onShown);
      document.removeEventListener("visibilitychange", onShown);
      window.removeEventListener("online", onOnline);
      window.removeEventListener("offline", onOffline);
    };
  }, []);
  return {
    now,
    expiry,
    isOnline,
    answered: (tag, lengthMs) => {
      const arrival = Date.now();
      setAnswer({ tag, endsAt: arrival + lengthMs });
      setNow(arrival);
    },
  };
}
