import { act, fireEvent, render, screen } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { guestRecentSearches, rememberGuestSearch } from "@/lib/recent-searches";
import { hsrLayout, remember, richmondTown } from "@/test/location";
import { HomeDiscovery } from "./HomeDiscovery";

// ST-119 (SCR-MC-03, ENG-01, DEC-104): the home's parts together: one place for the chip and for
// "Nearby", and a recent search removed where it is shown.

vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "guest", user: null }),
  getSession: () => ({ status: "guest", user: null }),
  restoreSession: () => Promise.resolve(),
}));
const api = vi.hoisted(() => ({
  getApproximateArea: vi.fn<() => Promise<unknown>>(),
  fetchNearby: vi.fn<(point: unknown, locale: string, signal: AbortSignal) => Promise<unknown>>(),
}));
vi.mock("@/lib/location-api", () => ({ getApproximateArea: api.getApproximateArea }));
vi.mock("@/lib/nearby-api", () => ({ fetchNearby: api.fetchNearby }));

const home = (
  <HomeDiscovery locale="en">
    <h1>Find shops near you</h1>
  </HomeDiscovery>
);

async function renderHome() {
  render(home);
  await act(async () => {});
}

const recentsRegion = () => screen.queryByRole("region", { name: "Your recent searches" });
const cross = (text: string) =>
  screen.getByRole("button", { name: `Remove ${text} from your recent searches` });

async function remove(text: string) {
  fireEvent.click(cross(text));
  await act(async () => {});
}

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  api.getApproximateArea.mockReset().mockResolvedValue(richmondTown);
  api.fetchNearby.mockReset().mockResolvedValue([]);
});

describe("the home's place", () => {
  it("isn't known to the server: its page names no area, has no Nearby, asks for nothing", () => {
    remember(hsrLayout);
    const html = renderToString(home);

    expect(html).toContain("Find shops near you");
    expect(html).not.toContain("Nearby");
    expect(html).not.toContain("HSR Layout");
    expect(api.getApproximateArea).not.toHaveBeenCalled();
    expect(api.fetchNearby).not.toHaveBeenCalled();
  });

  it("is looked up once, for the chip and for Nearby alike", async () => {
    await renderHome();

    expect(screen.getByRole("button", { name: /Approximate area: Richmond Town/ })).toBeVisible();
    expect(screen.getByRole("region", { name: "Nearby" })).toHaveTextContent("Richmond Town");
    expect(api.getApproximateArea).toHaveBeenCalledOnce();
    expect(api.fetchNearby).toHaveBeenCalledExactlyOnceWith(
      richmondTown.locality.centroid,
      "en",
      expect.any(AbortSignal),
    );
  });
});

describe("the home's recent searches", () => {
  it("lose the one that is removed, on this device too, and go with the last", async () => {
    rememberGuestSearch("scooter");
    rememberGuestSearch("fan");
    await renderHome();

    await remove("fan");

    expect(guestRecentSearches().map((recent) => recent.text)).toEqual(["scooter"]);
    expect(recentsRegion()).not.toHaveTextContent("fan");
    expect(cross("scooter")).toHaveFocus();

    await remove("scooter");

    expect(guestRecentSearches()).toEqual([]);
    expect(recentsRegion()).toBeNull();
  });
});
