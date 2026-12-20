"use client";

import { useEffect, useRef } from "react";
import type { CallGuard } from "@/lib/auth";
import { useProviderLocale } from "./ProviderLocale";

// The guard every provider write carries (ST-053 slice f; design §30.1 item 3, security S-48): the
// person the page is for, and a signal that aborts when the page goes. A sign-out or another
// person signing in, even in another tab during a token refresh, then sends nothing.

export function useCallGuard(): () => CallGuard {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? "";
  const controller = useRef(new AbortController());
  useEffect(() => {
    // A new controller per mount: React's development double mount aborts the first one.
    const current = new AbortController();
    controller.current = current;
    return () => current.abort();
  }, []);
  return () => ({ signal: controller.current.signal, userId });
}
