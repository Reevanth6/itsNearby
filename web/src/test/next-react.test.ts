import { createRequire } from "node:module";
import { afterEach, expect, it, vi } from "vitest";

// BUG-071: Next.js brings its own React, and that copy lost its place in the server's page when a
// part of it arrived while the browser was already waking it up. `patches/` holds React's own fix
// (facebook/react#35494) until a Next.js that has it; this reads the copy that visitors get.

type React = typeof import("react");
type ReactDomClient = typeof import("react-dom/client");

const load = createRequire(import.meta.url);

/** Next.js's own React as `next build` (production) or `next dev` (development) takes it. */
function reactOf(mode: "production" | "development") {
  vi.stubEnv("NODE_ENV", mode);
  for (const file of Object.keys(load.cache))
    if (/next[\\/]dist[\\/]compiled[\\/]/.test(file)) delete load.cache[file];
  return {
    react: load("next/dist/compiled/react") as React,
    client: load("next/dist/compiled/react-dom/client") as ReactDomClient,
  };
}

afterEach(() => vi.unstubAllEnvs());

it.each(["production", "development"] as const)(
  "BUG-071: a part that arrives late is taken as the server drew it (%s)",
  async (mode) => {
    const { react, client } = reactOf(mode);
    const { createElement, lazy, startTransition, useEffect } = react;
    // As Next.js hands over a part of a large page: an element of its own, there a moment later,
    // and marked then. Without the mark React goes another way, which had no fault.
    const arrival = Promise.resolve({ default: createElement("li", null, "Plumbing") as never });
    void arrival.then(() => Object.assign(arrival, { status: "fulfilled" }));
    const latePart = lazy(() => arrival);
    const awake = vi.fn();
    function Page() {
      useEffect(awake, []);
      return createElement("ul", null, latePart as never);
    }
    const page = document.createElement("div");
    page.innerHTML = "<ul><li>Plumbing</li></ul>";
    const drawnByServer = page.querySelector("li");
    const drawnAgain = vi.fn();

    startTransition(() => {
      client.hydrateRoot(page, createElement(Page), { onRecoverableError: drawnAgain });
    });

    await vi.waitFor(() => expect(awake).toHaveBeenCalled());
    expect(drawnAgain).not.toHaveBeenCalled();
    expect(page.querySelector("li")).toBe(drawnByServer);
  },
);
