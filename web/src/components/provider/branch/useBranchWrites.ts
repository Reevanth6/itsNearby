"use client";

import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import type { BranchOutcome } from "@/lib/branches-api";
import { useCallGuard } from "../use-call-guard";

// A branch page's writes (ST-053 slice c1; design §33.10 item 4, architect m1): one at a time
// across all its sections, each with the page's guard (S-56), and an answer that comes back after
// the page went (a sign-out, another person, another branch) dropped.

export type BranchWrites = {
  /** The section whose write is on its way, or null. */
  sending: string | null;
  /**
   * Sends once at a time; null when another write is on its way or the page went, so the caller
   * does nothing with it.
   */
  run: <T>(
    section: string,
    call: (guard: CallGuard) => Promise<BranchOutcome<T>>,
  ) => Promise<BranchOutcome<T> | null>;
};

export function useBranchWrites(): BranchWrites {
  const [sending, setSending] = useState<string | null>(null);
  // A ref, not the state: two taps before the next render must still see the first write.
  const isRunning = useRef(false);
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);
  const takeGuard = useCallGuard();
  const run: BranchWrites["run"] = async (section, call) => {
    if (isRunning.current) return null;
    isRunning.current = true;
    setSending(section);
    try {
      const outcome = await call(takeGuard());
      return isMounted.current ? outcome : null;
    } finally {
      // Even a call that throws frees the page for the next write.
      isRunning.current = false;
      if (isMounted.current) setSending(null);
    }
  };
  return { sending, run };
}
