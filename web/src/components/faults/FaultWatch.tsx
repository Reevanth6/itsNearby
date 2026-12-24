"use client";

import { usePathname } from "next/navigation";
import { useLayoutEffect } from "react";
import { reportFault, startPage, startReporting, stopReporting } from "@/lib/faults/report";
import { notePage } from "@/lib/faults/steps";

/**
 * Hears what no component catches on this page, and remembers which pages were open before it
 * (ST-088 design §4). In both root layouts; draws nothing.
 */
export function FaultWatch() {
  const pathname = usePathname();

  // Layout effects: React tells of a page that differed from the server's right after them, before
  // any other effect.
  useLayoutEffect(() => {
    startReporting();
    const onError = (event: ErrorEvent) => reportFault("script", event.error);
    const onRejection = (event: PromiseRejectionEvent) => reportFault("promise", event.reason);
    window.addEventListener("error", onError);
    window.addEventListener("unhandledrejection", onRejection);
    return () => {
      window.removeEventListener("error", onError);
      window.removeEventListener("unhandledrejection", onRejection);
      stopReporting();
    };
  }, []);

  useLayoutEffect(() => {
    startPage();
    notePage(pathname);
  }, [pathname]);

  return null;
}
