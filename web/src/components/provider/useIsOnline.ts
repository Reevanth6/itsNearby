"use client";

import { useSyncExternalStore } from "react";

// Whether the browser is online (design §12 "Offline": a banner, and every save disabled with the
// reason; the web keeps no queue). The listeners go when the last reader unmounts (§18 F7).

function subscribe(listener: () => void): () => void {
  window.addEventListener("online", listener);
  window.addEventListener("offline", listener);
  return () => {
    window.removeEventListener("online", listener);
    window.removeEventListener("offline", listener);
  };
}

/** The server render can't know, so it says online and the browser corrects it. */
export function useIsOnline(): boolean {
  return useSyncExternalStore(
    subscribe,
    () => navigator.onLine,
    () => true,
  );
}
