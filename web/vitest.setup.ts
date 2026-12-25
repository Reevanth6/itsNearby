import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";

afterEach(() => {
  cleanup();
});

// A unit test calls no server: one that forgets to replace `fetch` is refused here, where it used
// to reach whatever API runs on this machine (BUG-029).
globalThis.fetch = () => Promise.reject(new Error("A unit test called fetch without replacing it"));

// jsdom lays nothing out, so it has no ResizeObserver; the contact bar's room asks for one
// (ST-066).
globalThis.ResizeObserver ??= class {
  observe() {}
  unobserve() {}
  disconnect() {}
};

// The tests cover both languages, as the Kannada pages stay in the code; what ships is English only
// (ST-096), which `english-only.test.tsx` and the e2e's `english-only.spec.ts` cover.
process.env.NEXT_PUBLIC_LANGUAGES = "en,kn";
