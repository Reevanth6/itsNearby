"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { restoreSession, useSession } from "@/lib/auth";
import { mayActAsPlatformAdmin, type EnforcementOutcome } from "@/lib/enforcement-api";

/**
 * One thing a staff page reads by its id (ST-081 slice 3). A reload keeps what is shown until the
 * new answer comes, so the page and its focus don't jump after a change; another id or another
 * person starts from nothing, and a late answer about the old one is dropped (CS-40).
 */
export function useStaffRead<T>(id: string, read: (id: string) => Promise<EnforcementOutcome<T>>) {
  const session = useSession();
  const userId = session.user?.id ?? null;
  const [loaded, setLoaded] = useState<EnforcementOutcome<T> | null>(null);
  const [isStale, setIsStale] = useState(false);
  const [reloads, setReloads] = useState(0);
  const shown = useRef<EnforcementOutcome<T> | null>(null);
  const show = useCallback((next: EnforcementOutcome<T> | null) => {
    shown.current = next;
    setLoaded(next);
  }, []);

  useEffect(() => {
    void restoreSession();
  }, []);

  useEffect(() => {
    show(null);
    setIsStale(false);
  }, [id, userId, show]);

  useEffect(() => {
    if (userId === null) return;
    let isCurrent = true;
    void read(id).then((next) => {
      if (!isCurrent) return;
      // No answer to a reload: the last page stays, marked, rather than hiding what a change did.
      const isKept =
        shown.current?.status === "done" &&
        next.status === "refused" &&
        next.refusal === "unavailable";
      setIsStale(isKept);
      if (!isKept) show(next);
    });
    return () => {
      isCurrent = false;
    };
  }, [id, userId, read, reloads, show]);

  return { session, loaded, isStale, reload: () => setReloads((count) => count + 1) };
}

/**
 * Whether the signed-in person may act as a platform admin (suspend, lock, decide the admins' cases); null until
 * it is known (UX-AD-02, API-90.4).
 */
export function useMayActAsPlatformAdmin(): boolean | null {
  const userId = useSession().user?.id ?? null;
  const [may, setMay] = useState<boolean | null>(null);
  useEffect(() => {
    setMay(null);
    if (userId === null) return;
    let isCurrent = true;
    void mayActAsPlatformAdmin().then((next) => {
      if (isCurrent) setMay(next);
    });
    return () => {
      isCurrent = false;
    };
  }, [userId]);
  return may;
}
