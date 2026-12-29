import { act, fireEvent, screen, waitFor } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { ApproximateArea, Choice } from "@/lib/location";
import {
  chip,
  home,
  hsrLayout,
  nearSarjapura,
  remember,
  remembered,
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
    const unread = { stored: null, origin: null };
    const html = renderToString(<LocationChip locale="en" visitor={unread} formId="site-search" />);

    expect(html).toContain("Bengaluru");
    // A 48 px chip from the first paint (NFR-11.1).
    expect(html).toContain('<div class="location">');
    expect(html).not.toContain("<input");
    expect(api.getApproximateArea).not.toHaveBeenCalled();
  });
});

describe("a first visit (LOC-01.7, DEC-016)", () => {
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
  });

  it("shows no credit when the API gives none (the development fake)", async () => {
    api.getApproximateArea.mockResolvedValue({ ...richmondTown, attribution: null });

    await renderChip();

    await screen.findByRole("button", { name: /Richmond Town/ });
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
  });

  it("asks for an area when the IP isn't in Bengaluru: there is no default (owner, DEC-016)", async () => {
    api.getApproximateArea.mockResolvedValue(null);

    await renderChip();

    expect(
      await screen.findByRole("button", { name: "Choose your area, search location" }),
    ).toBeVisible();
    expect(screen.queryByText(/Bengaluru centre|Showing results around/)).not.toBeInTheDocument();
    expect(searchOrigin()).toEqual({});
  });

  it("asks for an area when the approximate area can't be had", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    api.getApproximateArea.mockRejectedValue(new Error("network"));

    await renderChip();

    await screen.findByRole("button", { name: "Choose your area, search location" });
    expect(warn).toHaveBeenCalledWith("Approximate area request failed", expect.any(Error));
  });

  it("opens the picker from “Choose your area”", async () => {
    api.getApproximateArea.mockResolvedValue(null);
    await renderChip();

    fireEvent.click(await screen.findByRole("button", { name: /^Choose your area/ }));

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
  ])("names %s by its source (LOC-01.9)", async (_, choice, name) => {
    remember(choice);

    await renderChip();

    expect(chip()).toHaveAccessibleName(`${name} · last used, search location`);
  });

  it(`says ${BRAND_NAME} covers Bengaluru for a fix outside it (LOC-01.6)`, async () => {
    remember(fixFrom(1, { isInServiceRegion: false, point: { lat: 12.296, lon: 76.639 } }));

    await renderChip();

    expect(screen.getByRole("status")).toHaveTextContent(
      `${BRAND_NAME} currently covers Bengaluru.`,
    );
  });

  it("leads from a place outside Bengaluru to the nearest area it serves (ST-119)", async () => {
    remember(fixFrom(1, { isInServiceRegion: false, nearestServedArea: nearSarjapura }));
    await renderChip();
    expect(screen.getByRole("status")).toHaveTextContent(
      `${BRAND_NAME} currently covers Bengaluru.` +
        "The nearest area we serve is Sarjapura, about 14 km away.",
    );

    fireEvent.click(screen.getByRole("button", { name: "Search near Sarjapura" }));

    // As if it had been picked by name: rounded, and with the search in the address (LOC-01.9).
    expect(remembered().lastUsed).toMatchObject({ source: "LOCALITY", label: "Sarjapura" });
    expect(searchOrigin()).toEqual({ lat: "12.861", lon: "77.786" });
    expect(chip()).toHaveAccessibleName("Sarjapura, search location");
    expect(chip()).toHaveFocus();
    expect(screen.queryByText(/nearest area we serve/)).not.toBeInTheDocument();
  });

  it.each([
    ["none is near enough", { nearestServedArea: null }],
    ["an older page kept the fix", {}],
  ])("names no area when %s", async (_case, changes) => {
    remember(fixFrom(1, { isInServiceRegion: false, ...changes }));

    await renderChip();

    expect(screen.getByRole("status")).toHaveTextContent(/covers Bengaluru\.$/);
    expect(screen.queryByRole("button", { name: /^Search near/ })).not.toBeInTheDocument();
  });

  it.each([
    ["a fix", fixFrom(1)],
    [
      "a saved place",
      { ...hsrLayout, source: "SAVED", place: { label: "HOME", customName: null } },
    ],
  ])(
    "sends no point with a search from %s: it would say where the visitor is",
    async (_case, place) => {
      // DEC-026 item 7: the results page keeps the point with its history entry instead.
      remember(place as Choice);

      await renderChip();

      expect(searchOrigin()).toEqual({});
    },
  );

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

  it("offers no Bengaluru centre to skip to (owner, DEC-016)", async () => {
    api.getApproximateArea.mockResolvedValue(null);
    await renderChip();

    fireEvent.click(await screen.findByRole("button", { name: /^Choose your area/ }));

    expect(screen.queryByRole("button", { name: /Bengaluru centre/ })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Close" }));
    expect(chip()).toHaveAccessibleName("Choose your area, search location");
    expect(chip()).toHaveFocus();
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
