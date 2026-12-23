import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";

afterEach(() => {
  cleanup();
});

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
