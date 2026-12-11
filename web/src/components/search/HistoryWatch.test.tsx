import { act, render } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { entryOf, entrySnapshot, pushSearch } from "@/lib/results-history";
import { newHistoryEntry } from "@/test/search-results";
import { HistoryWatch } from "./HistoryWatch";

// ST-035 (DEC-026 item 7; design note, section 4a, race 11): what the layout puts on every page so
// the results page's history store hears Back from any of them, and each URL the site shows.

vi.mock("next/navigation", async () =>
  (await import("@/test/following-history")).navigationFollowingHistory(),
);

const HOME = { lat: 12.912, lon: 77.638 };
const WORK = { lat: 12.972, lon: 77.595 };

/** Goes back, and waits until the browser is there. */
function back(): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.back();
  });
}

beforeEach(() => {
  newHistoryEntry("/en/search?q=fan");
  window.dispatchEvent(new PopStateEvent("popstate"));
});

describe("the history watch", () => {
  it("shows nothing", () => {
    const { container } = render(<HistoryWatch />);

    expect(container).toBeEmptyDOMElement();
  });

  it("has the store forget the entry Back came to once the site shows another URL", async () => {
    pushSearch("q=fan", HOME);
    pushSearch("q=light", WORK);
    await back();
    render(<HistoryWatch />);

    // Next.js links: to another page before the results page is there, then to the same search.
    act(() => window.history.pushState({ __NA: true }, "", "/en/categories"));
    act(() => window.history.pushState({ __NA: true }, "", "/en/search?q=fan"));

    expect(entryOf(entrySnapshot()).point).toBeNull();
  });
});
