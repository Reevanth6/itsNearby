import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { StoredSearch } from "@/lib/search-store";
import { NOW, pageOfFans } from "@/test/search-results";
import { SearchNotices } from "./SearchNotices";

// ST-035 (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2): what the API says about the search it ran.

const onSearchOffered = vi.fn();
const onSearchWithoutPlace = vi.fn();
const show = (overrides: Partial<StoredSearch>) =>
  render(
    <SearchNotices
      locale="en"
      search={{ ...pageOfFans(1, 2), answeredAt: NOW, isContinuing: false, ...overrides }}
      offeredHref={(offered) =>
        offered.kind === "CATEGORY"
          ? `/en/search?categoryId=${offered.id}&lat=12.935&lon=77.624`
          : `/en/search?q=plumber+whitfield&queryPlace=${offered.id}&lat=12.935&lon=77.624`
      }
      onSearchOffered={onSearchOffered}
      onSearchWithoutPlace={onSearchWithoutPlace}
    />,
  );
const offerPlumbing = () =>
  show({ didYouMean: { kind: "CATEGORY", id: "cat-1", name: "Plumbing" } });

/** Whether the page kept the click from the browser; the browser never follows it here. */
let wasPrevented: boolean | null = null;
const keepFromBrowser = (event: Event) => {
  wasPrevented = event.defaultPrevented;
  event.preventDefault();
};
beforeEach(() => {
  onSearchOffered.mockReset();
  onSearchWithoutPlace.mockReset();
  wasPrevented = null;
  document.addEventListener("click", keepFromBrowser);
});
afterEach(() => document.removeEventListener("click", keepFromBrowser));

describe("the notices", () => {
  it("homes found are businesses: single houses and rooms aren't listed (RENT-09)", () => {
    const note = /Showing PGs, hostels and service apartments\./;

    const { container, unmount } = show({ rental: { kind: "HOME" } });
    expect(container).toHaveTextContent(note);
    unmount();
    // The empty answer says it itself, and a bike shop needs no note.
    const { container: empty, unmount: closeEmpty } = show({ rental: { kind: "HOME" }, cards: [] });
    expect(empty).not.toHaveTextContent(note);
    closeEmpty();
    const { container: bikes } = show({ rental: { kind: "ITEM", category: "Self-drive rentals" } });
    expect(bikes).not.toHaveTextContent(note);
  });

  it("other words than the typed ones are said, with what they are (DEC-110)", () => {
    show({ otherWords: { typed: "best {shown} carpentar", shown: "carpenter" } });

    // The typed words are shown as they are, whatever is in them.
    expect(screen.getByRole("status")).toHaveTextContent(
      "Nothing found for “best {shown} carpentar”. Showing results for “carpenter”.",
    );
  });

  it("a list with nothing left to show isn't 'showing results' for other words", () => {
    show({ otherWords: { typed: "carpentar", shown: "carpenter" }, cards: [] });

    expect(screen.queryByRole("status")).toBeNull();
  });

  it("a place taken from the query is named, and can be taken off (SRCH-03.1)", () => {
    const { container } = show({ placeFromQuery: "Whitefield" });

    expect(container).toHaveTextContent(
      "Near Whitefield, from your search Use my location instead",
    );
    fireEvent.click(screen.getByRole("button", { name: "Use my location instead" }));
    expect(onSearchWithoutPlace).toHaveBeenCalledOnce();
  });

  it("a category meant instead links to its results from the same place (SRCH-03.2)", () => {
    const { container } = offerPlumbing();

    expect(container).toHaveTextContent("Did you mean Plumbing?");
    expect(screen.getByRole("link", { name: "Plumbing" })).toHaveAttribute(
      "href",
      "/en/search?categoryId=cat-1&lat=12.935&lon=77.624",
    );
  });

  it("a click on it searches here, from the place of the results (DEC-026 item 12)", () => {
    offerPlumbing();

    fireEvent.click(screen.getByRole("link", { name: "Plumbing" }));

    expect(onSearchOffered).toHaveBeenCalledExactlyOnceWith({
      kind: "CATEGORY",
      id: "cat-1",
      name: "Plumbing",
    });
    expect(wasPrevented).toBe(true);
  });

  it.each(["metaKey", "ctrlKey", "shiftKey", "altKey"])(
    "a click with %s is the browser's: a new tab opens the link itself",
    (modifier) => {
      offerPlumbing();

      fireEvent.click(screen.getByRole("link", { name: "Plumbing" }), { [modifier]: true });

      expect(onSearchOffered).not.toHaveBeenCalled();
      expect(wasPrevented).toBe(false);
    },
  );

  it("a place meant instead links to the same words with that place taken (DEC-026 item 4)", () => {
    const whitefield = { kind: "LOCATION", id: "l-1", name: "Whitefield" } as const;
    const { container } = show({ didYouMean: whitefield });

    expect(container).toHaveTextContent("Did you mean Whitefield?");
    const link = screen.getByRole("link", { name: "Whitefield" });
    expect(link).toHaveAttribute(
      "href",
      "/en/search?q=plumber+whitfield&queryPlace=l-1&lat=12.935&lon=77.624",
    );
    fireEvent.click(link);
    expect(onSearchOffered).toHaveBeenCalledExactlyOnceWith(whitefield);
    expect(wasPrevented).toBe(true);
  });

  it("a widened radius, a place outside Bengaluru and missing third parties are said", () => {
    show({
      radiusKm: 20,
      notices: ["RADIUS_EXPANDED", "OUTSIDE_COVERAGE", "THIRD_PARTY_UNAVAILABLE"],
    });

    expect(screen.getByText(/Showing results within 20 km/)).toBeVisible();
    expect(screen.getByText(`${BRAND_NAME} currently covers Bengaluru.`)).toBeVisible();
    expect(screen.getByText("Some nearby businesses may be missing.")).toBeVisible();
  });

  it("a widened radius that found nothing isn't 'showing results'", () => {
    const { container } = show({ cards: [], notices: ["RADIUS_EXPANDED"] });

    expect(container).toBeEmptyDOMElement();
  });
});
