import { act, renderHook } from "@testing-library/react";
import { createElement, useInsertionEffect } from "react";
import { renderToString } from "react-dom/server";
import { beforeEach, describe, expect, it } from "vitest";
import { pushSearch, searchAgain } from "@/lib/results-history";
import { keptPoint } from "@/lib/search-arrival";
import { newHistoryEntry } from "@/test/search-results";
import { isSamePoint, useKeptPoint } from "./use-kept-point";

// ST-035 (DEC-026 item 7; design note, section 4a): the point kept with a history entry is read
// with the entry's path and query, and taken only once those are the ones the page has from
// Next.js. A point that someone else's write drops is gone on with, and written back.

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

  it("goes on with a point that Next.js's write dropped, and writes it back", () => {
    act(() => pushSearch("q=fan", HOME));
    const { result, rerender } = renderHook(() => useKeptPoint("/en/search", "q=fan"));

    // After a reload, Back to an entry with another query: Next.js asks the server for the page
    // and writes the entry's state anew, with its own fields only.
    act(() => {
      window.history.replaceState({ __NA: true }, "");
      rerender();
    });

    expect(result.current).toEqual(HOME);
    expect(keptPoint()).toEqual(HOME);
  });

  it("writes back a point that Next.js drops in the commit that shows its entry", async () => {
    act(() => pushSearch("q=fan", HOME));
    act(() => pushSearch("q=light", WORK));
    const { result, rerender } = renderHook(
      ({ query }) => {
        // Next.js's write, as after a reload: in the commit that hands on the older entry's URL,
        // after the page has read the entry.
        useInsertionEffect(() => {
          if (query === "q=fan") window.history.replaceState({ __NA: true }, "");
        }, [query]);
        return useKeptPoint("/en/search", query);
      },
      { initialProps: { query: "q=light" } },
    );

    await act(back);
    rerender({ query: "q=fan" });

    expect(result.current).toEqual(HOME);
    expect(keptPoint()).toEqual(HOME);
  });

  it("takes it when the page itself leaves the point out", () => {
    act(() => pushSearch("q=fan", HOME));
    const { result } = renderHook(() => useKeptPoint("/en/search", "q=fan"));

    act(() => searchAgain("q=fan", null));

    expect(result.current).toBeNull();
    expect(keptPoint()).toBeNull();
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
