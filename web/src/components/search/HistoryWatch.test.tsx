import { act, render } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { entryOf, entrySnapshot, pushSearch } from "@/lib/results-history";
import {
  dropState,
  freshHistoryEntry,
  goBack,
  HOME,
  newHistoryEntry,
  WORK,
} from "@/test/search-results";
import { HistoryWatch } from "./HistoryWatch";

// ST-035 (DEC-026 item 7; design note, section 4a, race 11): what the layout puts on every page so
// the results page's history store hears Back from any of them, and each URL the site shows.

/** The path Next.js still shows while the browser has moved on; null when it follows at once. */
const lagging = vi.hoisted(() => ({ path: null as string | null }));

vi.mock("next/navigation", async () => {
  const following = (await import("@/test/following-history")).navigationFollowingHistory();
  const usePathname = () => {
    const path = following.usePathname();
    return lagging.path ?? path;
  };
  return { ...following, usePathname };
});

beforeEach(() => {
  lagging.path = null;
  freshHistoryEntry();
});

describe("the history watch", () => {
  it("shows nothing", () => {
    const { container } = render(<HistoryWatch />);

    expect(container).toBeEmptyDOMElement();
  });

  it("has the store forget the entry Back came to once the site shows another URL", async () => {
    pushSearch("q=fan", HOME);
    pushSearch("q=light", WORK);
    await goBack();
    render(<HistoryWatch />);

    // Next.js links: to another page before the results page is there, then to the same search.
    act(() => window.history.pushState({ __NA: true }, "", "/en/categories"));
    act(() => window.history.pushState({ __NA: true }, "", "/en/search?q=fan"));

    expect(entryOf(entrySnapshot()).point).toBeNull();
  });

  // After a reload the watch goes live a moment after the rest of the page. When Back comes in
  // between, the first URL it tells is that of the page Back has just left.
  it("has the store keep it when the page Back left tells its own URL late (BUG-072)", async () => {
    pushSearch("q=fan", HOME);
    newHistoryEntry("/en");
    lagging.path = "/en";
    await goBack();

    render(<HistoryWatch />);
    dropState();

    expect(entryOf(entrySnapshot()).point).toEqual(HOME);
  });
});
