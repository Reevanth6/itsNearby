import { act, fireEvent, screen, waitFor } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ApproximateArea, Choice } from "@/lib/location";
import {
  chip,
  home,
  hsrLayout,
  remember,
  renderChip,
  richmondTown,
  searchOrigin,
} from "@/test/location";
import { LocationChip } from "./LocationChip";

const api = vi.hoisted(() => ({
  MAX_LOCALITY_QUERY_LENGTH: 60,
  getApproximateArea:
    vi.fn<(locale: string, signal: AbortSignal) => Promise<ApproximateArea | null>>(),
  searchLocalities: vi.fn(),
  reverseGeocode: vi.fn(),
}));
vi.mock("@/lib/location-api", () => api);

const geolocation = vi.hoisted(() => ({ currentFix: vi.fn() }));
vi.mock("@/lib/geolocation", () => geolocation);

const HOUR_MS = 60 * 60 * 1_000;

function fixFrom(hoursAgo: number, changes: Partial<Choice> = {}): Choice {
  return {
    source: "CURRENT",
    point: { lat: 12.971, lon: 77.594 },
    localityId: null,
    isApproximate: false,
    isInServiceRegion: true,
    chosenAt: new Date(Date.now() - hoursAgo * HOUR_MS).toISOString(),
    ...changes,
  } as Choice;
}

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  api.getApproximateArea.mockResolvedValue(richmondTown);
});

describe("before this device's storage is read", () => {
  it("says Bengaluru and sends no origin, in the server render too (SCR-WC-01)", () => {
    const html = renderToString(<LocationChip locale="en" formId="site-search" />);

    expect(html).toContain("Bengaluru");
    // Styled as the chip from the first paint, so nothing shifts when storage is read (NFR-11.1).
    expect(html).toContain('<div class="location">');
    expect(html).not.toContain("<input");
    expect(api.getApproximateArea).not.toHaveBeenCalled();
  });
});

describe("a first visit (LOC-01.7, LOC-01.3)", () => {
  it("says Bengaluru while the approximate area loads, and sends no origin yet", async () => {
    api.getApproximateArea.mockReturnValue(new Promise(() => {}));

    await renderChip();

    expect(chip()).toHaveAccessibleName("Bengaluru, search location");
    expect(searchOrigin()).toEqual({});
  });

  it("names the approximate area with its DB-IP credit, and keeps its point out of the URL (AC-LOC-01.7)", async () => {
    await renderChip();

    expect(await screen.findByRole("button", { name: /Richmond Town/ })).toHaveAccessibleName(
      "Approximate area: Richmond Town · Change, search location",
    );
    const credit = screen.getByRole("link", { name: "IP Geolocation by DB-IP" });
    expect(credit).toHaveAttribute("href", "https://db-ip.com");
    expect(credit).toHaveAttribute("lang", "en");
    // Derived from the IP: never in a URL, browser history or access log; the search resolves it.
    expect(searchOrigin()).toEqual({});
    expect(api.getApproximateArea).toHaveBeenCalledWith("en", expect.any(AbortSignal));
    // Owner, DEC-014: an approximate area is not the Bengaluru-centre banner.
    expect(screen.queryByText(/Showing results around Bengaluru/)).not.toBeInTheDocument();
  });

  it("shows no credit when the API gives none (the development fake)", async () => {
    api.getApproximateArea.mockResolvedValue({ ...richmondTown, attribution: null });

    await renderChip();

    await screen.findByRole("button", { name: /Richmond Town/ });
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
  });

  it("uses the Bengaluru centre, with its banner, when the IP isn't in Bengaluru", async () => {
    api.getApproximateArea.mockResolvedValue(null);

    await renderChip();

    expect(
      await screen.findByRole("button", { name: "Bengaluru centre, search location" }),
    ).toBeVisible();
    expect(screen.getByText(/Showing results around Bengaluru —/)).toBeVisible();
    expect(searchOrigin()).toEqual({});
  });

  it("uses the Bengaluru centre when the approximate area can't be had", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    api.getApproximateArea.mockRejectedValue(new Error("network"));

    await renderChip();

    await screen.findByRole("button", { name: "Bengaluru centre, search location" });
    expect(warn).toHaveBeenCalledWith("Approximate area request failed", expect.any(Error));
  });

  it("lets the visitor set their area from the banner", async () => {
    api.getApproximateArea.mockResolvedValue(null);
    await renderChip();

    fireEvent.click(await screen.findByRole("button", { name: "set your area" }));

    expect(screen.getByRole("region", { name: "Choose your area" })).toBeVisible();
  });

  it("cancels the approximate area when the chip goes, and drops a late answer", async () => {
    let answer: (area: ApproximateArea) => void = () => {};
    api.getApproximateArea.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    const { unmount } = await renderChip();
    const signal = api.getApproximateArea.mock.calls[0]![1];

    unmount();
    await act(async () => answer(richmondTown));

    expect(signal.aborted).toBe(true);
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("says nothing about a request it cancelled itself", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    let fail: (error: Error) => void = () => {};
    api.getApproximateArea.mockReturnValue(new Promise((_, reject) => (fail = reject)));
    const { unmount } = await renderChip();

    unmount();
    await act(async () => fail(new DOMException("aborted", "AbortError")));

    expect(warn).not.toHaveBeenCalled();
  });

  it("asks in Kannada on the Kannada site", async () => {
    await renderChip("kn");

    expect(await screen.findByRole("button", { name: /Richmond Town/ })).toHaveAccessibleName(
      "ಅಂದಾಜು ಪ್ರದೇಶ: Richmond Town · ಬದಲಿಸಿ, ಹುಡುಕುವ ಸ್ಥಳ",
    );
    expect(api.getApproximateArea).toHaveBeenCalledWith("kn", expect.any(AbortSignal));
  });
});

describe("a place remembered from an earlier visit (LOC-01.8)", () => {
  it("is used as last used, with no location prompt, fix or IP lookup (AC-LOC-01.8)", async () => {
    remember(hsrLayout);

    await renderChip();

    expect(chip()).toHaveAccessibleName("HSR Layout · last used, search location");
    expect(searchOrigin()).toEqual({ lat: "12.912", lon: "77.638" });
    expect(geolocation.currentFix).not.toHaveBeenCalled();
    expect(api.getApproximateArea).not.toHaveBeenCalled();
  });

  it("asks whether a fix older than 24 hours is still right, and opens the picker", async () => {
    remember(fixFrom(25));
    await renderChip();
    expect(chip()).toHaveAccessibleName("Current location · last used, search location");

    fireEvent.click(screen.getByRole("button", { name: "Location may have changed – update?" }));

    expect(screen.getByRole("region", { name: "Choose your area" })).toBeVisible();
  });

  it("doesn't ask about a recent fix", async () => {
    remember(fixFrom(2));

    await renderChip();

    expect(screen.queryByText(/may have changed/)).not.toBeInTheDocument();
  });

  it.each<[string, Choice, string]>([
    ["a fix less accurate than 1 km", fixFrom(1, { isApproximate: true }), "Approximate location"],
    ["Home", { ...hsrLayout, source: "SAVED", place: { label: "HOME", customName: null } }, "Home"],
    ["Work", { ...hsrLayout, source: "SAVED", place: { label: "WORK", customName: null } }, "Work"],
    [
      "an Other place",
      { ...hsrLayout, source: "SAVED", place: { label: "OTHER", customName: "Gym" } },
      "Gym",
    ],
    [
      "the centre",
      {
        source: "CENTRE",
        point: { lat: 12.972, lon: 77.595 },
        localityId: null,
        chosenAt: hsrLayout.chosenAt,
      },
      "Bengaluru centre",
    ],
  ])("names %s by its source (LOC-01.9)", async (_, choice, name) => {
    remember(choice);

    await renderChip();

    expect(chip()).toHaveAccessibleName(`${name} · last used, search location`);
    // A chosen centre is the visitor's choice, so no "set your area" banner.
    expect(screen.queryByText(/Showing results around Bengaluru/)).not.toBeInTheDocument();
  });

  it("says itsNearby covers Bengaluru for a fix outside it, and still searches from it (LOC-01.6)", async () => {
    remember(fixFrom(1, { isInServiceRegion: false, point: { lat: 12.296, lon: 76.639 } }));

    await renderChip();

    expect(screen.getByRole("status")).toHaveTextContent("itsNearby currently covers Bengaluru.");
    expect(searchOrigin()).toEqual({ lat: "12.296", lon: "76.639" });
  });

  it("is in the visitor's language on the Kannada site", async () => {
    remember({ ...hsrLayout, source: "SAVED", place: { label: "HOME", customName: null } }, [home]);

    await renderChip("kn");

    expect(chip(/ಹುಡುಕುವ ಸ್ಥಳ/)).toHaveAccessibleName("ಮನೆ · ಕೊನೆಯದಾಗಿ ಬಳಸಿದ್ದು, ಹುಡುಕುವ ಸ್ಥಳ");
  });
});

describe("the picker (SCR-MC-02)", () => {
  it("opens from the chip, which says it is expanded and controls it", async () => {
    remember(hsrLayout);
    await renderChip();
    expect(chip()).toHaveAttribute("aria-expanded", "false");
    expect(chip()).not.toHaveAttribute("aria-controls");

    fireEvent.click(chip());

    const picker = screen.getByRole("region", { name: "Choose your area" });
    expect(chip()).toHaveAttribute("aria-expanded", "true");
    expect(chip()).toHaveAttribute("aria-controls", picker.id);
  });

  it.each([
    ["the chip again", () => fireEvent.click(chip())],
    ["Close", () => fireEvent.click(screen.getByRole("button", { name: "Close" }))],
    [
      "Escape",
      () =>
        fireEvent.keyDown(screen.getByRole("searchbox", { name: "Search for an area" }), {
          key: "Escape",
        }),
    ],
  ])("closes with %s, and focus goes back to the chip", async (_, close) => {
    remember(hsrLayout);
    await renderChip();
    fireEvent.click(chip());

    close();

    expect(screen.queryByRole("region", { name: "Choose your area" })).not.toBeInTheDocument();
    expect(chip()).toHaveFocus();
  });

  it("ignores other keys", async () => {
    remember(hsrLayout);
    await renderChip();
    fireEvent.click(chip());

    fireEvent.keyDown(screen.getByRole("searchbox", { name: "Search for an area" }), { key: "a" });

    expect(screen.getByRole("region", { name: "Choose your area" })).toBeVisible();
  });

  it("uses the Bengaluru centre when the visitor skips, without the banner (LOC-01.3)", async () => {
    api.getApproximateArea.mockResolvedValue(null);
    await renderChip();
    fireEvent.click(await screen.findByRole("button", { name: "set your area" }));

    fireEvent.click(screen.getByRole("button", { name: "Use Bengaluru centre" }));

    expect(chip()).toHaveAccessibleName("Bengaluru centre, search location");
    expect(chip()).toHaveFocus();
    expect(screen.queryByText(/Showing results around Bengaluru/)).not.toBeInTheDocument();
    // The API's own default (LOC-01.3), so the two can't drift apart.
    expect(searchOrigin()).toEqual({});
  });

  it("shows no saved places section when there is nothing to list or save", async () => {
    await renderChip();
    fireEvent.click(await screen.findByRole("button", { name: /Richmond Town/ }));

    expect(screen.queryByRole("heading", { name: "Saved places" })).not.toBeInTheDocument();
  });

  it("is in Kannada on the Kannada site", async () => {
    remember(hsrLayout);
    await renderChip("kn");

    fireEvent.click(chip(/ಹುಡುಕುವ ಸ್ಥಳ/));

    expect(screen.getByRole("region", { name: "ನಿಮ್ಮ ಪ್ರದೇಶವನ್ನು ಆಯ್ಕೆಮಾಡಿ" })).toBeVisible();
    expect(screen.getByRole("button", { name: "ಪ್ರಸ್ತುತ ಸ್ಥಳವನ್ನು ಬಳಸಿ" })).toBeVisible();
    await waitFor(() => expect(screen.getByRole("button", { name: "ಮುಚ್ಚಿ" })).toBeVisible());
  });
});
