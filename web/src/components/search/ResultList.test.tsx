import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { searchPageOf } from "@/lib/search-answer";
import type { MoreState } from "@/lib/search-run";
import type { StoredSearch } from "@/lib/search-store";
import { offerCard, potentialSellerCard, providerCard, searchAnswer } from "@/test/search";
import { NOW, offerNumbered } from "@/test/search-results";
import { RadiusEnd, ResultList } from "./ResultList";

// ST-035 (SCR-MC-05, SRCH-01.1, SRCH-X3, SRCH-X4): the groups, and what comes after the last card.

const sendContactClick = vi.hoisted(() => vi.fn());
vi.mock("@/lib/contact-click", () => ({ sendContactClick }));

const onLoadMore = vi.fn();
const onWiden = vi.fn();

/** The observers of the page, for a test to say what comes into view. */
const observers: { seen: (isIntersecting: boolean) => void; element: Element | null }[] = [];
class ScriptedObserver {
  private readonly entry: (typeof observers)[number];
  constructor(callback: (entries: { isIntersecting: boolean }[]) => void) {
    this.entry = { seen: (isIntersecting) => callback([{ isIntersecting }]), element: null };
    observers.push(this.entry);
  }
  observe(element: Element) {
    this.entry.element = element;
  }
  disconnect() {
    this.entry.element = null;
  }
}

function searchOf(cards: Record<string, unknown>[], overrides: Partial<StoredSearch> = {}) {
  const page = searchPageOf(searchAnswer(cards))!;
  return { ...page, answeredAt: NOW, isContinuing: false, ...overrides };
}

const list = (search: StoredSearch, more: MoreState = { status: "ready" }) => (
  <ResultList
    locale="en"
    search={search}
    more={more}
    signInHref="/en/signin?returnTo=x"
    onLoadMore={onLoadMore}
    onWiden={onWiden}
  />
);
const fans = (count: number) => Array.from({ length: count }, (_, i) => offerNumbered(i + 1));

beforeEach(() => {
  observers.length = 0;
  onLoadMore.mockClear();
  onWiden.mockClear();
  vi.stubGlobal("IntersectionObserver", ScriptedObserver);
  return () => vi.unstubAllGlobals();
});

describe("the groups", () => {
  it("counts a Call tap's rank in the answer's order, across the groups (ENG-04, ST-042)", () => {
    const signedIn = { contactAccess: "AVAILABLE", primaryPhone: "+919876543210" };
    render(list(searchOf([potentialSellerCard(), providerCard(signedIn)])));

    fireEvent.click(screen.getByRole("link", { name: "Call Sri Lakshmi Plumbing Works" }));

    expect(sendContactClick).toHaveBeenCalledExactlyOnceWith(expect.any(String), "CALL", {
      resultKind: "PROVIDER",
      rankPosition: 2,
    });
  });

  it("confirmed offers come first and shops that may sell it last, whatever the distance", () => {
    const far = offerCard({ distanceKm: 4.9 });
    const near = potentialSellerCard({ distanceKm: 0.1 });

    render(list(searchOf([far, providerCard(), near])));

    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "Confirmed by providers",
      "Businesses and services",
      "Businesses that may sell this",
    ]);
    expect(screen.getAllByRole("heading", { level: 3 }).map((h) => h.textContent)).toEqual([
      "Crompton ceiling fan 1200 mm",
      "Sri Lakshmi Plumbing Works",
      "Ganesh Electricals",
    ]);
    expect(screen.getByText(/They have not confirmed this item/)).toBeVisible();
    expect(screen.queryByText("No provider has confirmed this item nearby")).toBeNull();
  });

  it("a grocer's tap fitting is related, under the plumbers (DEC-114)", () => {
    const fitting = offerCard({ title: "Tap and pipe fitting", group: "RELATED" });
    const elsewhere = providerCard({ branchId: "b-9", name: "Motor Works", group: "RELATED" });

    render(list(searchOf([...fans(1), providerCard(), fitting, elsewhere])));

    const sections = screen.getAllByRole("heading", { level: 2 }).map((heading) => [
      heading.textContent,
      ...within(heading.parentElement!)
        .getAllByRole("heading", { level: 3 })
        .map((title) => title.textContent),
    ]);
    expect(sections).toEqual([
      ["Confirmed by providers", "Fan 1"],
      ["Businesses and services", "Sri Lakshmi Plumbing Works"],
      ["Related results", "Tap and pipe fitting", "Motor Works"],
    ]);
  });

  it("a search for a shop lists the shops first, as the API sends them (DEC-110, BUG-011)", () => {
    render(list(searchOf([providerCard(), ...fans(6)], { nextCursor: "cursor-2" })));

    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "Businesses and services",
      "Confirmed by providers",
    ]);
    // The next page is asked for at the fifth card from the end of the page (SRCH-X3).
    const titles = screen.getAllByRole("heading", { level: 3 }).map((h) => h.textContent);
    expect(within(observers[0].element as HTMLElement).getByRole("heading")).toHaveTextContent(
      titles.at(-5)!,
    );
  });

  it("only shops that may sell it: says first that nobody has confirmed it", () => {
    render(list(searchOf([potentialSellerCard()])));

    expect(screen.getByRole("status")).toHaveTextContent(
      "No provider has confirmed this item nearby",
    );
  });
});

describe("the next page (SRCH-X3)", () => {
  it("is asked for when the fifth card from the end comes into view", () => {
    render(list(searchOf(fans(20), { nextCursor: "cursor-2" })));
    expect(within(observers[0].element as HTMLElement).getByText("Fan 16")).toBeVisible();

    act(() => observers[0].seen(false));
    expect(onLoadMore).not.toHaveBeenCalled();
    act(() => observers[0].seen(true));

    expect(onLoadMore).toHaveBeenCalledWith("scroll");
  });

  it("is asked for from the first card of a page with fewer than five", () => {
    render(list(searchOf(fans(3), { nextCursor: "cursor-2" })));

    expect(within(observers[0].element as HTMLElement).getByText("Fan 1")).toBeVisible();
  });

  it("is watched for again after each page, and no longer at the end", () => {
    const { rerender } = render(list(searchOf(fans(20), { nextCursor: "cursor-2" })));

    rerender(list(searchOf(fans(40), { nextCursor: "cursor-3" })));
    expect(observers[0].element).toBeNull();
    expect(within(observers[1].element as HTMLElement).getByText("Fan 36")).toBeVisible();

    rerender(list(searchOf(fans(45))));
    expect(observers[1].element).toBeNull();
    expect(observers).toHaveLength(2);
  });

  it("can be asked for by the button, also where nothing can be observed", () => {
    vi.stubGlobal("IntersectionObserver", undefined);
    render(list(searchOf(fans(20), { nextCursor: "cursor-2" })));

    fireEvent.click(screen.getByRole("button", { name: "Show more results" }));

    expect(onLoadMore).toHaveBeenCalledWith("button");
  });

  it("shows skeletons while it loads, and why it failed with a way to try again", () => {
    const search = searchOf(fans(20), { nextCursor: "cursor-2" });
    const { rerender } = render(list(search, { status: "loading" }));
    expect(screen.getByRole("status")).toHaveTextContent("Searching…");

    rerender(list(search, { status: "failed", correlationId: null }));
    fireEvent.click(screen.getByRole("button", { name: "Try again" }));

    expect(screen.getAllByRole("article")).toHaveLength(20);
    expect(onLoadMore).toHaveBeenCalledWith("button");
  });

  it("a guest at 200 results is offered sign-in (SRCH-X4)", () => {
    render(list(searchOf(fans(1), { nextCursor: "c" }), { status: "signInRequired" }));

    expect(screen.getByRole("link", { name: "Sign in to see more results" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=x",
    );
  });
});

describe("the end of the list", () => {
  it.each([
    [5, "Widen search to 10 km", 10],
    [7, "Widen search to 10 km", 10],
    [20, "Widen search to 50 km", 50],
  ])("at %d km offers the next radius", (radiusKm, name, wider) => {
    render(list(searchOf(fans(3), { radiusKm })));
    expect(screen.getByText(`That is everything within ${radiusKm} km.`)).toBeVisible();

    fireEvent.click(screen.getByRole("button", { name }));

    expect(onWiden).toHaveBeenCalledWith(wider);
  });

  it("at 50 km there is nothing wider", () => {
    render(list(searchOf(fans(3), { radiusKm: 50 })));

    expect(screen.queryByRole("button")).toBeNull();
  });

  it("at 1,000 results says so, and doesn't call it everything (SRCH-X4)", () => {
    render(<RadiusEnd locale="en" search={searchOf(fans(1_000))} onWiden={onWiden} />);

    expect(screen.getByText(/These are the first 1000 results/)).toBeVisible();
    expect(screen.queryByText(/That is everything/)).toBeNull();
  });
});
