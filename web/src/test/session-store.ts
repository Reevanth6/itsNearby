import { act } from "@testing-library/react";
import { useSyncExternalStore } from "react";
import { vi } from "vitest";
import type { Session } from "@/lib/auth";

// A session that changes while the page is open, as the real one does (BUG-063). For
// `vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth)`.

export const UNKNOWN: Session = { status: "unknown", user: null };
export const GUEST: Session = { status: "guest", user: null };

let session: Session = UNKNOWN;
const listeners = new Set<() => void>();

function set(next: Session): void {
  session = next;
  listeners.forEach((listener) => listener());
}

/** Signs in, or out, as another tab would: the page hears of it. */
export const become = (next: Session) => act(() => set(next));

/** Before a test renders anything. */
export function startAs(next: Session): void {
  session = next;
  auth.signOut.mockClear();
  auth.restoreSession.mockClear();
}

export const auth = {
  useSession: () =>
    useSyncExternalStore(
      (listener) => {
        listeners.add(listener);
        return () => listeners.delete(listener);
      },
      () => session,
    ),
  getSession: () => session,
  restoreSession: vi.fn(() => Promise.resolve()),
  /** A guest at once, whatever the API says later. */
  signOut: vi.fn((_options?: { allDevices?: boolean }) => {
    set(GUEST);
    return Promise.resolve();
  }),
  onStateRefusal: () => () => {},
  currentAccessToken: () => null,
};
