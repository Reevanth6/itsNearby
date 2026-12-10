import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { StoredSearch } from "@/lib/search-store";
import { NOW, pageOfFans } from "@/test/search-results";
import { SearchNotices } from "./SearchNotices";

// ST-035 (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2): what the API says about the search it ran.

const show = (overrides: Partial<StoredSearch>) =>
  render(
    <SearchNotices
      locale="en"
      search={{ ...pageOfFans(1, 2), answeredAt: NOW, isContinuing: false, ...overrides }}
    />,
  );

describe("the notices", () => {
  it("a place taken from the query is named (SRCH-03.1)", () => {
    show({ placeFromQuery: "Whitefield" });

    expect(screen.getByText("Near Whitefield, from your search")).toBeVisible();
  });

  it("a category meant instead opens its results (SRCH-03.2)", () => {
    const { container } = show({ didYouMean: { kind: "CATEGORY", id: "cat-1", name: "Plumbing" } });

    expect(container).toHaveTextContent("Did you mean Plumbing?");
    expect(screen.getByRole("link", { name: "Plumbing" })).toHaveAttribute(
      "href",
      "/en/search?categoryId=cat-1",
    );
  });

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
