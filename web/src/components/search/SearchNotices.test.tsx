import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { StoredSearch } from "@/lib/search-store";
import { NOW, pageOfFans } from "@/test/search-results";
import { SearchNotices } from "./SearchNotices";

// ST-035 (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2): what the API says about the search it ran.

const onSearchCategory = vi.fn();
const show = (overrides: Partial<StoredSearch>) =>
  render(
    <SearchNotices
      locale="en"
      search={{ ...pageOfFans(1, 2), answeredAt: NOW, isContinuing: false, ...overrides }}
      categoryHref={(categoryId) => `/en/search?categoryId=${categoryId}&lat=12.935&lon=77.624`}
      onSearchCategory={onSearchCategory}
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
  onSearchCategory.mockReset();
  wasPrevented = null;
  document.addEventListener("click", keepFromBrowser);
});
afterEach(() => document.removeEventListener("click", keepFromBrowser));

describe("the notices", () => {
  it("a place taken from the query is named (SRCH-03.1)", () => {
    show({ placeFromQuery: "Whitefield" });

    expect(screen.getByText("Near Whitefield, from your search")).toBeVisible();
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

    expect(onSearchCategory).toHaveBeenCalledExactlyOnceWith({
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

      expect(onSearchCategory).not.toHaveBeenCalled();
      expect(wasPrevented).toBe(false);
    },
  );

  it("a place meant instead is text, until the API can apply it (DEC-026 item 4)", () => {
    const { container } = show({ didYouMean: { kind: "LOCATION", id: "l-1", name: "HSR Layout" } });

    expect(container).toHaveTextContent("Did you mean HSR Layout?");
    expect(screen.queryByRole("link")).toBeNull();
  });

  it("a widened radius, a place outside Bengaluru and missing third parties are said", () => {
    show({
      radiusKm: 20,
      notices: ["RADIUS_EXPANDED", "OUTSIDE_COVERAGE", "THIRD_PARTY_UNAVAILABLE"],
    });

    expect(screen.getByText(/Showing results within 20 km/)).toBeVisible();
    expect(screen.getByText("itsNearby currently covers Bengaluru.")).toBeVisible();
    expect(screen.getByText("Some nearby businesses may be missing.")).toBeVisible();
  });

  it("a widened radius that found nothing isn't 'showing results'", () => {
    const { container } = show({ cards: [], notices: ["RADIUS_EXPANDED"] });

    expect(container).toBeEmptyDOMElement();
  });
});
