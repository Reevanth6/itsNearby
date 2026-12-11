import { useSyncExternalStore } from "react";

// For tests of the results page: `useSearchParams` that follows the History API, as Next.js's does.

const listeners = new Set<() => void>();

function tellListeners(): void {
  listeners.forEach((listener) => listener());
}

function follow(): void {
  for (const method of ["pushState", "replaceState"] as const) {
    const original = window.history[method].bind(window.history);
    window.history[method] = (...change) => {
      original(...change);
      // Next.js hands on a URL only when the call names one.
      if (change[2] !== undefined) tellListeners();
    };
  }
  window.addEventListener("popstate", tellListeners);
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** What `vi.mock("next/navigation", ...)` returns in a results page test; called once a file. */
export function navigationFollowingHistory() {
  follow();
  return {
    usePathname: () => useSyncExternalStore(subscribe, () => window.location.pathname),
    useSearchParams: () =>
      new URLSearchParams(useSyncExternalStore(subscribe, () => window.location.search)),
  };
}
