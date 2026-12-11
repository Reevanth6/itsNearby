import { act, renderHook } from "@testing-library/react";
import { createElement } from "react";
import { renderToString } from "react-dom/server";
import { beforeEach, describe, expect, it } from "vitest";
import { pushSearch } from "@/lib/results-history";
import { newHistoryEntry } from "@/test/search-results";
import { isSamePoint, useKeptPoint } from "./use-kept-point";

// ST-035 (DEC-026 item 7; design note, section 4a): the point kept with a history entry is read
// with the entry's query, and taken only once that is the query the page has from Next.js.

const HOME = { lat: 12.912, lon: 77.638 };
const WORK = { lat: 12.972, lon: 77.595 };

/** Goes back, and waits until the browser is there. */
function back(): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.back();
  });
}

beforeEach(() => newHistoryEntry("/en/search?q=fan"));

describe("the kept point of the search on screen", () => {
  it("is none for an entry without one, and the entry's own for one with it", () => {
    const without = renderHook(() => useKeptPoint("/en/search", "q=fan"));
    expect(without.result.current).toBeNull();

    act(() => pushSearch("q=fan", HOME));

    expect(without.result.current).toEqual(HOME);
  });

  it("stays the search's own while the entry has changed and the URL hasn't arrived", () => {
    act(() => pushSearch("q=fan", HOME));
    const { result, rerender } = renderHook(({ query }) => useKeptPoint("/en/search", query), {
      initialProps: { query: "q=fan" },
    });

    // The page pushes another search: the entry is new at once, Next.js's URL a render later.
    act(() => pushSearch("q=light", WORK));
    expect(result.current).toEqual(HOME);

    rerender({ query: "q=light" });
    expect(result.current).toEqual(WORK);
  });

  it("follows Back to an entry with another point only with its URL", async () => {
    act(() => pushSearch("q=fan", HOME));
    act(() => pushSearch("q=light", WORK));
    const { result, rerender } = renderHook(({ query }) => useKeptPoint("/en/search", query), {
      initialProps: { query: "q=light" },
    });

    await act(back);
    expect(result.current).toEqual(WORK);

    rerender({ query: "q=fan" });
    expect(result.current).toEqual(HOME);
  });

  it("isn't taken from an entry of the other language's page with the same query", async () => {
    act(() => pushSearch("q=fan", HOME));
    newHistoryEntry("/kn/search?q=fan");
    const { result, rerender } = renderHook(({ path }) => useKeptPoint(path, "q=fan"), {
      initialProps: { path: "/kn/search" },
    });
    expect(result.current).toBeNull();

    // Back to the English entry: its point isn't the Kannada search's.
    await act(back);
    expect(result.current).toBeNull();

    rerender({ path: "/en/search" });
    expect(result.current).toEqual(HOME);
  });

  it("isn't known for a URL the page has never seen with its entry", () => {
    act(() => pushSearch("q=fan", HOME));
    const { result, rerender } = renderHook(({ query }) => useKeptPoint("/en/search", query), {
      initialProps: { query: "q=fan" },
    });
    act(() => pushSearch("q=light", WORK));
    act(() => pushSearch("q=tap", null));

    // Next.js hands on the first of two pushes: its entry is already behind.
    rerender({ query: "q=light" });

    expect(result.current).toBeUndefined();
  });

  it("isn't known on the server, which has no history", () => {
    const Probe = () => createElement("p", null, String(useKeptPoint("/en/search", "q=fan")));

    expect(renderToString(createElement(Probe))).toBe("<p>undefined</p>");
  });
});

describe("two points", () => {
  it.each([
    [HOME, { ...HOME }, true],
    [null, null, true],
    [HOME, null, false],
    [HOME, { ...HOME, lon: 77.7 }, false],
    [HOME, { ...HOME, lat: 12.9 }, false],
  ])("%o and %o are the same: %s", (one, other, expected) => {
    expect(isSamePoint(one, other)).toBe(expected);
  });
});
