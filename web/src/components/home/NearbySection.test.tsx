import { act, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Choice, Origin, Point } from "@/lib/location";
import type { ResultCard } from "@/lib/search-answer";
import { NearbySection } from "./NearbySection";

// ST-119 (ENG-01, SCR-MC-03, DEC-104): the verified businesses near the visitor's place.

const api = vi.hoisted(() => ({
  fetchNearby: vi.fn<(point: unknown, locale: string, signal: AbortSignal) => Promise<unknown>>(),
}));
vi.mock("@/lib/nearby-api", () => ({ fetchNearby: api.fetchNearby }));

const indiranagar: Point = { lat: 12.978, lon: 77.641 };
const whitefield: Point = { lat: 12.97, lon: 77.75 };
const chosen = (choice: object): Origin => ({
  kind: "CHOSEN",
  isLastUsed: false,
  isStale: false,
  choice: { localityId: null, chosenAt: "2026-12-28T09:00:00Z", ...choice } as Choice,
});
const area = (label: string, point = indiranagar) => chosen({ source: "LOCALITY", label, point });
const fix = chosen({
  source: "CURRENT",
  point: indiranagar,
  isApproximate: false,
  isInServiceRegion: true,
});

const card = (over: Partial<ResultCard> = {}): ResultCard => ({
  key: "PROVIDER:branch-1",
  kind: "PROVIDER",
  group: "BUSINESS",
  title: "Ravi Electricals",
  name: "Ravi Electricals",
  slug: "ravi-electricals",
  offer: null,
  brand: null,
  model: null,
  branchId: "0193b000-0000-7000-8000-0000000000bb",
  distanceKm: 0.4,
  isLocationApproximate: false,
  coversYourArea: false,
  localityName: "Indiranagar",
  hours: null,
  categories: [],
  price: null,
  stock: null,
  rental: null,
  isStay: false,
  disclaimer: null,
  isVerifiedProvider: true,
  isManaged: true,
  rating: null,
  hasPhone: true,
  contact: null,
  ...over,
});

const section = (origin: Origin | null) => <NearbySection locale="en" origin={origin} />;

async function renderNear(origin: Origin | null) {
  const view = render(section(origin));
  await act(async () => {});
  return view;
}

const region = () => screen.getByRole("region", { name: "Nearby" });

beforeEach(() => {
  api.fetchNearby.mockReset().mockResolvedValue([card()]);
});

describe("the home's businesses nearby", () => {
  it("lists them in the answer's order, each opening its page, with place and label", async () => {
    api.fetchNearby.mockResolvedValue([
      card(),
      card({
        key: "PROVIDER:branch-2",
        branchId: "0193b000-0000-7000-8000-0000000000cc",
        name: "Meena Home Plumbing",
        slug: null,
        distanceKm: null,
        coversYourArea: true,
        localityName: "Domlur",
      }),
    ]);

    await renderNear(area("Indiranagar"));

    const [first, second] = within(region()).getAllByRole("listitem");
    expect(within(first).getByRole("link", { name: "Ravi Electricals" })).toHaveAttribute(
      "href",
      "/en/b/ravi-electricals-0193b000-0000-7000-8000-0000000000bb",
    );
    expect(first).toHaveTextContent("Indiranagar · 400 m");
    // BUG-101: one tap from the mark to what it means.
    expect(
      within(first).getByRole("link", { name: "Verified business: What this means" }),
    ).toHaveAttribute("href", "/en/legal/verified-business");
    expect(second).toHaveTextContent("Domlur · Serves your area");
    expect(api.fetchNearby).toHaveBeenCalledExactlyOnceWith(
      indiranagar,
      "en",
      expect.any(AbortSignal),
    );
  });

  it.each([
    [true, "good"],
    [false, "bad"],
  ])(
    "says whether each is open now (%s), and nothing when it isn't known",
    async (isOpen, tone) => {
      api.fetchNearby.mockResolvedValue([
        card({ hours: { isOpen, today: [] } }),
        card({ key: "PROVIDER:branch-2" }),
      ]);

      const { container } = await renderNear(area("Indiranagar"));

      const states = container.querySelectorAll(".state");
      expect(states).toHaveLength(1);
      expect(states[0]).toHaveClass(tone);
    },
  );

  it("shows cards in outline while they load, said once to a screen reader", () => {
    api.fetchNearby.mockReturnValue(new Promise(() => {}));

    render(section(area("Indiranagar")));

    expect(within(region()).getByRole("status")).toHaveTextContent("Loading businesses near you");
    expect(screen.queryByRole("link")).toBeNull();
  });

  it.each([
    ["an area", area("Whitefield"), "near Whitefield"],
    [
      "an approximate area",
      {
        kind: "APPROXIMATE",
        area: {
          locality: { id: "l-1", name: "Richmond Town", centroid: indiranagar, area: null },
          attribution: null,
        },
      } satisfies Origin,
      "near Richmond Town",
    ],
    ["the visitor's own fix", fix, "near you"],
  ])("says when there is none near %s", async (_, origin, near) => {
    api.fetchNearby.mockResolvedValue([]);

    await renderNear(origin);

    expect(region()).toHaveTextContent(
      `We're still adding verified businesses ${near}. Search to see more listings.`,
    );
  });

  it.each([
    ["it isn't known yet", null],
    ["none is known", { kind: "NONE" } satisfies Origin],
  ])("shows nothing and asks nothing while the place is unknown: %s", async (_, origin) => {
    const { container } = await renderNear(origin);

    expect(container).toBeEmptyDOMElement();
    expect(api.fetchNearby).not.toHaveBeenCalled();
  });

  it("shows nothing when the answer fails", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    api.fetchNearby.mockRejectedValue(new Error("/v1/discovery/home answered 503"));

    const { container } = await renderNear(area("Indiranagar"));

    expect(container).toBeEmptyDOMElement();
    expect(warn).toHaveBeenCalledWith("Nearby businesses request failed", expect.any(Error));
  });

  it("asks again from another place, and never shows the first place's answer for it", async () => {
    const answers: ((cards: ResultCard[]) => void)[] = [];
    api.fetchNearby.mockImplementation(() => new Promise((resolve) => answers.push(resolve)));
    const { rerender } = render(section(area("Indiranagar")));

    rerender(section(area("Whitefield", whitefield)));
    expect(api.fetchNearby.mock.calls[0][2].aborted).toBe(true);
    await act(async () => answers[0]([card()]));
    expect(within(region()).getByRole("status")).toBeInTheDocument();
    await act(async () => answers[1]([card({ name: "Whitefield Lights" })]));

    expect(screen.getAllByRole("link").map((link) => link.textContent)).toEqual([
      "Whitefield Lights",
      "Verified business",
    ]);
  });

  it("takes the first place's businesses away while it asks for the second's", async () => {
    const { rerender } = await renderNear(area("Indiranagar"));
    expect(within(region()).getByRole("link", { name: "Ravi Electricals" })).toBeVisible();
    api.fetchNearby.mockReturnValue(new Promise(() => {}));

    rerender(section(area("Whitefield", whitefield)));

    expect(screen.queryByRole("link", { name: "Ravi Electricals" })).toBeNull();
    expect(within(region()).getByRole("status")).toBeInTheDocument();
  });

  it("says nothing of a request the page gave up", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    let fail: (error: Error) => void = () => {};
    api.fetchNearby.mockReturnValue(new Promise((_, reject) => (fail = reject)));
    const { unmount } = render(section(area("Indiranagar")));

    unmount();
    await act(async () => fail(new DOMException("Gone", "AbortError")));

    expect(warn).not.toHaveBeenCalled();
  });
});
