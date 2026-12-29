import { act, fireEvent, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { Fix } from "@/lib/geolocation";
import type { ApproximateArea, Locality } from "@/lib/location";
import type { ReverseGeocode } from "@/lib/location-api";
import {
  chip,
  koramangala,
  nearSarjapura,
  openPicker,
  remembered,
  richmondTown,
  searchBox,
  searchOrigin,
  typeArea,
  vinayakaLayout,
} from "@/test/location";

const api = vi.hoisted(() => ({
  MAX_LOCALITY_QUERY_LENGTH: 60,
  getApproximateArea:
    vi.fn<(locale: string, signal: AbortSignal) => Promise<ApproximateArea | null>>(),
  searchLocalities:
    vi.fn<(query: string, locale: string, signal: AbortSignal) => Promise<Locality[]>>(),
  reverseGeocode: vi.fn<(point: unknown, locale: string) => Promise<ReverseGeocode>>(),
}));
vi.mock("@/lib/location-api", () => api);

// The real FixError, the same class however often the modules are reset (renderChip).
const geolocation = await vi.hoisted(async () => ({
  ...(await vi.importActual<typeof import("@/lib/geolocation")>("@/lib/geolocation")),
  currentFix: vi.fn<() => Promise<Fix>>(),
}));
vi.mock("@/lib/geolocation", () => geolocation);

const fixInKoramangala: Fix = { point: { lat: 12.935, lon: 77.624 }, isApproximate: false };
const inKoramangala: ReverseGeocode = {
  localityId: koramangala.id,
  localityName: "Koramangala",
  isInServiceRegion: true,
  nearestServedArea: null,
};

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  api.getApproximateArea.mockResolvedValue(richmondTown);
  api.searchLocalities.mockResolvedValue([koramangala, vinayakaLayout]);
  api.reverseGeocode.mockResolvedValue(inKoramangala);
  geolocation.currentFix.mockResolvedValue(fixInKoramangala);
});

describe("locality search (LOC-01, API-20.7)", () => {
  it("lists localities as the visitor types, with their areas and the OSM credit", async () => {
    await openPicker();

    typeArea("ko");

    expect(await screen.findByRole("button", { name: "Koramangala" })).toBeVisible();
    // DEC-014: same-named places are told apart by their area.
    expect(screen.getByRole("button", { name: "Vinayaka Layout · Halasuru" })).toBeVisible();
    expect(screen.getByText("Areas matching “ko”")).toHaveAttribute("role", "status");
    expect(screen.getByRole("link", { name: "© OpenStreetMap contributors" })).toHaveAttribute(
      "href",
      "https://www.openstreetmap.org/copyright",
    );
    expect(api.searchLocalities).toHaveBeenCalledWith("ko", "en", expect.any(AbortSignal));
  });

  it("uses the chosen locality's centroid over the approximate area, rounded, and remembers it (AC-LOC-01, DEC-016)", async () => {
    await openPicker();
    typeArea("kora");

    fireEvent.click(await screen.findByRole("button", { name: "Koramangala" }));

    expect(chip()).toHaveAccessibleName("Koramangala, search location");
    expect(screen.queryByRole("link", { name: "IP Geolocation by DB-IP" })).not.toBeInTheDocument();
    expect(chip()).toHaveFocus();
    expect(searchOrigin()).toEqual({ lat: "12.935", lon: "77.624" });
    expect(remembered().lastUsed).toMatchObject({
      source: "LOCALITY",
      localityId: koramangala.id,
      label: "Koramangala",
      point: { lat: 12.935, lon: 77.624 },
    });
  });

  it("waits for 2 characters (UX SearchBar)", async () => {
    await openPicker();

    typeArea(" k ");
    await act(() => new Promise((resolve) => setTimeout(resolve, 400)));

    expect(api.searchLocalities).not.toHaveBeenCalled();
    expect(screen.queryByRole("list")).not.toBeInTheDocument();
  });

  it("searches once the visitor pauses, and cancels a search the next keystroke replaces", async () => {
    let answerFirst: (localities: Locality[]) => void = () => {};
    api.searchLocalities.mockImplementationOnce(
      (_query, _locale, signal) =>
        new Promise((resolve, reject) => {
          answerFirst = resolve;
          signal.addEventListener("abort", () => reject(new DOMException("aborted", "AbortError")));
        }),
    );
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    await openPicker();

    typeArea("ko");
    await waitFor(() => expect(api.searchLocalities).toHaveBeenCalledTimes(1));
    const firstSignal = api.searchLocalities.mock.calls[0]![2];
    typeArea("kor");
    typeArea("kora");

    expect(firstSignal.aborted).toBe(true);
    expect(await screen.findByText("Areas matching “kora”")).toBeVisible();
    expect(api.searchLocalities.mock.calls.map((call) => call[0])).toEqual(["ko", "kora"]);
    expect(warn).not.toHaveBeenCalled();
    answerFirst([]);
  });

  it("never lists an answer to an earlier query", async () => {
    await openPicker();
    typeArea("ko");
    await screen.findByRole("button", { name: "Koramangala" });

    typeArea("vin");

    expect(screen.queryByRole("button", { name: "Koramangala" })).not.toBeInTheDocument();
    expect(await screen.findByText("Areas matching “vin”")).toBeVisible();
  });

  it("says when nothing matches", async () => {
    api.searchLocalities.mockResolvedValue([]);
    await openPicker();

    typeArea("zz");

    expect(await screen.findByText("No areas match “zz”.")).toBeVisible();
    expect(screen.queryByRole("link", { name: /OpenStreetMap/ })).not.toBeInTheDocument();
  });

  it("offers the search text instead when localities can't load (SCR-MC-02)", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    api.searchLocalities.mockRejectedValue(new Error("/v1/localities answered 503"));
    await openPicker();

    typeArea("ko");

    expect(await screen.findByText(/add the area to your search instead/)).toHaveClass("error");
    expect(warn).toHaveBeenCalledWith("Locality search failed", expect.any(Error));
  });

  it("keeps the query within the API's 60 code units", async () => {
    await openPicker();

    expect(searchBox()).toHaveAttribute("maxLength", "60");
  });

  it("searches in Kannada on the Kannada site", async () => {
    await openPicker("kn");

    fireEvent.change(screen.getByRole("searchbox", { name: "ಪ್ರದೇಶವನ್ನು ಹುಡುಕಿ" }), {
      target: { value: "ಕೋರ" },
    });

    expect(await screen.findByText("“ಕೋರ” ಗೆ ಹೊಂದುವ ಪ್ರದೇಶಗಳು")).toBeVisible();
    expect(screen.getByRole("link", { name: "© OpenStreetMap ಕೊಡುಗೆದಾರರು" })).toBeVisible();
    expect(api.searchLocalities).toHaveBeenCalledWith("ಕೋರ", "kn", expect.any(AbortSignal));
  });
});

describe("use current location (LOC-01.1, D029)", () => {
  function useCurrentLocation() {
    fireEvent.click(screen.getByRole("button", { name: "Use current location" }));
  }

  it("asks only when tapped, then uses the fix and remembers it (LOC-01.8)", async () => {
    await openPicker();
    expect(geolocation.currentFix).not.toHaveBeenCalled();

    useCurrentLocation();

    await waitFor(() => expect(chip()).toHaveAccessibleName("Current location, search location"));
    expect(api.reverseGeocode).toHaveBeenCalledWith(fixInKoramangala.point, "en");
    // A fix says where the visitor is, so the search form doesn't carry it (DEC-026 item 7).
    expect(searchOrigin()).toEqual({});
    expect(remembered().lastUsed).toMatchObject({
      source: "CURRENT",
      point: fixInKoramangala.point,
      localityId: koramangala.id,
      isApproximate: false,
      isInServiceRegion: true,
    });
    expect(chip()).toHaveFocus();
  });

  it("says it is getting the location, and can't be tapped twice meanwhile", async () => {
    geolocation.currentFix.mockReturnValue(new Promise(() => {}));
    await openPicker();

    useCurrentLocation();

    expect(screen.getByRole("button", { name: "Use current location" })).toBeDisabled();
    expect(await screen.findByText("Getting your location…")).toHaveClass("muted");
  });

  it("names a fix less accurate than 1 km approximate (SCR-MC-02, LOC-01.4)", async () => {
    geolocation.currentFix.mockResolvedValue({ ...fixInKoramangala, isApproximate: true });
    await openPicker();

    useCurrentLocation();

    await waitFor(() =>
      expect(chip()).toHaveAccessibleName("Approximate location, search location"),
    );
  });

  it(`uses a fix outside Bengaluru and says what ${BRAND_NAME} covers (LOC-01.6)`, async () => {
    api.reverseGeocode.mockResolvedValue({
      localityId: null,
      localityName: null,
      isInServiceRegion: false,
      nearestServedArea: nearSarjapura,
    });
    await openPicker();

    useCurrentLocation();

    expect(await screen.findByText(`${BRAND_NAME} currently covers Bengaluru.`)).toBeVisible();
    expect(remembered().lastUsed).toMatchObject({
      isInServiceRegion: false,
      localityId: null,
      nearestServedArea: nearSarjapura,
    });
    expect(screen.getByRole("button", { name: "Search near Sarjapura" })).toBeVisible();
  });

  it("still uses the fix when the region can't be checked, keeping it unknown", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    api.reverseGeocode.mockRejectedValue(new Error("network"));
    await openPicker();

    useCurrentLocation();

    await waitFor(() => expect(chip()).toHaveAccessibleName("Current location, search location"));
    expect(screen.queryByText(/currently covers Bengaluru/)).not.toBeInTheDocument();
    expect(warn).toHaveBeenCalledWith("Reverse geocoding failed", expect.any(Error));
    // Not called inside, so not offered for saving: LOC-02.1 keeps saved places near Bengaluru.
    expect(remembered().lastUsed).toMatchObject({
      localityId: null,
      isInServiceRegion: null,
      nearestServedArea: null,
    });
    fireEvent.click(chip());
    expect(screen.queryByRole("button", { name: "Save place" })).not.toBeInTheDocument();
  });

  it.each([
    ["denied", "Location is off. Choose an area instead."],
    ["failed", "Couldn't get location. Choose an area instead."],
  ] as const)(
    "when %s, says so and moves to the locality search (LOC-01.2 screen)",
    async (reason, text) => {
      geolocation.currentFix.mockRejectedValue(new geolocation.FixError(reason));
      await openPicker();

      useCurrentLocation();

      expect(await screen.findByText(text)).toHaveClass("error");
      expect(searchBox()).toHaveFocus();
      expect(screen.getByRole("button", { name: "Use current location" })).toBeEnabled();
      expect(chip()).toHaveAccessibleName(/Richmond Town/);
    },
  );

  it("treats any other failure as a failed fix", async () => {
    geolocation.currentFix.mockRejectedValue(new TypeError("unexpected"));
    await openPicker();

    useCurrentLocation();

    expect(await screen.findByText("Couldn't get location. Choose an area instead.")).toBeVisible();
    expect(searchBox()).toHaveFocus();
  });

  it.each([
    ["a fix", () => Promise.resolve(fixInKoramangala)],
    ["a failure", () => Promise.reject(new geolocation.FixError("failed"))],
  ])("drops %s that arrives after the picker closed, leaving focus alone", async (_, answer) => {
    let release: () => void = () => {};
    geolocation.currentFix.mockReturnValue(
      new Promise<void>((resolve) => (release = resolve)).then(answer),
    );
    await openPicker();
    useCurrentLocation();
    fireEvent.click(screen.getByRole("button", { name: "Close" }));
    const elsewhere = screen.getByRole("search");
    elsewhere.tabIndex = -1;
    elsewhere.focus();

    await act(async () => release());

    expect(chip()).toHaveAccessibleName(/Richmond Town/);
    expect(elsewhere).toHaveFocus();
    expect(localStorage.getItem("itsnearby.location")).toBeNull();
  });
});
