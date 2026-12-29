import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { getApproximateArea, reverseGeocode, searchLocalities } from "./location-api";

// Every request has a time limit; the tests hold it, to end it when they choose.
const limit = vi.hoisted(() => ({ controller: new AbortController() }));
vi.mock("@/lib/timeout", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/timeout")>()),
  timeoutSignal: () => limit.controller.signal,
}));

const koramangala = {
  id: "0193a000-0000-7000-8000-000000000001",
  name: "Koramangala",
  centroid: { lat: 12.9352, lon: 77.6245 },
  area: null,
};

const fetchMock = vi.fn<typeof fetch>();

function json(status: number, body: unknown) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

function requested() {
  const [url, init] = fetchMock.mock.calls[0]!;
  return { url: String(url), init: init! };
}

beforeEach(() => {
  vi.stubGlobal("fetch", fetchMock);
  limit.controller = new AbortController();
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
  fetchMock.mockReset();
});

describe("location API from the browser (ST-024)", () => {
  it("searches localities in the page's language, cancellable by the caller (API-20.7)", async () => {
    fetchMock.mockResolvedValue(json(200, { items: [koramangala] }));
    const controller = new AbortController();

    const localities = await searchLocalities("kora", "kn", controller.signal);

    expect(localities).toEqual([koramangala]);
    expect(requested().url).toBe("http://localhost:5080/v1/localities?q=kora&lang=kn");
    controller.abort("newer search");
    expect(requested().init.signal?.reason).toBe("newer search");
  });

  it.each([
    ["no items", {}],
    ["JSON null", null],
    ["items that aren't a list", { items: koramangala }],
    ["a locality with no name", { items: [koramangala, { ...koramangala, name: undefined }] }],
    ["an area that isn't text", { items: [{ ...koramangala, area: 7 }] }],
  ])(
    "fails a locality search answered with %s, so the picker says so (CS-17)",
    async (_, answer) => {
      fetchMock.mockResolvedValue(json(200, answer));

      await expect(searchLocalities("kora", "en", new AbortController().signal)).rejects.toThrow(
        "/v1/localities answered an unexpected shape",
      );
    },
  );

  it("gives up on a locality search that stalls, so the picker can say so (SCR-MC-02)", async () => {
    fetchMock.mockResolvedValue(json(200, { items: [] }));

    await searchLocalities("kora", "en", new AbortController().signal);
    limit.controller.abort("timed out");

    expect(requested().init.signal?.reason).toBe("timed out");
  });

  it("sends no cookie: the location endpoints are for guests", async () => {
    fetchMock.mockResolvedValue(json(200, { items: [] }));

    await searchLocalities("kora", "en", new AbortController().signal);

    expect(requested().init.credentials).toBeUndefined();
  });

  const outside = { localityId: null, localityName: null, isInServiceRegion: false };

  it("answers a fix outside Bengaluru with no locality, keeping only the known fields (LOC-01.6)", async () => {
    const nearestServedArea = { locality: koramangala, distanceKm: 14 };
    fetchMock.mockResolvedValue(json(200, { ...outside, nearestServedArea, distanceKm: 12 }));

    expect(await reverseGeocode({ lat: 12.3, lon: 76.6 }, "en")).toStrictEqual({
      ...outside,
      nearestServedArea,
    });
  });

  it.each([
    ["none is near enough", { ...outside, nearestServedArea: null }],
    ["the API is of the release before", outside],
  ])("answers no nearest area when %s (ST-119)", async (_, answer) => {
    fetchMock.mockResolvedValue(json(200, answer));

    expect((await reverseGeocode({ lat: 12.3, lon: 76.6 }, "en")).nearestServedArea).toBeNull();
  });

  it.each([
    ["no region", { localityId: null, localityName: null }],
    [
      "a locality id that isn't text",
      { localityId: 7, localityName: null, isInServiceRegion: true },
    ],
    ["no locality name", { localityId: null, isInServiceRegion: false }],
    ["a nearest area without its locality", { ...outside, nearestServedArea: { distanceKm: 14 } }],
    [
      "a distance that isn't a number",
      { ...outside, nearestServedArea: { locality: koramangala, distanceKm: "14" } },
    ],
    ["JSON null", null],
  ])(
    "fails a reverse geocode answered with %s, so the region is unknown (CS-17)",
    async (_, answer) => {
      fetchMock.mockResolvedValue(json(200, answer));

      await expect(reverseGeocode({ lat: 12.935, lon: 77.625 }, "en")).rejects.toThrow(
        "/v1/geocode/reverse answered an unexpected shape",
      );
    },
  );

  it("asks which locality a rounded fix is in, timing out a stalled answer (API-20.8)", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.example.test");
    vi.stubEnv("WEB_SERVER_API_BASE_URL", undefined);
    const answer = {
      localityId: koramangala.id,
      localityName: "Koramangala",
      isInServiceRegion: true,
      nearestServedArea: null,
    };
    fetchMock.mockResolvedValue(json(200, answer));

    expect(await reverseGeocode({ lat: 12.935, lon: 77.625 }, "en")).toEqual(answer);
    expect(requested().url).toBe(
      "https://api.example.test/v1/geocode/reverse?lat=12.935&lon=77.625&lang=en",
    );
    expect(requested().init.signal).toBe(limit.controller.signal);
  });

  it("gets the approximate area with its attribution (LOC-01.7)", async () => {
    const attribution = "IP Geolocation by DB-IP";
    fetchMock.mockResolvedValue(json(200, { locality: koramangala, attribution }));

    const chip = new AbortController();

    expect(await getApproximateArea("en", chip.signal)).toEqual({
      locality: koramangala,
      attribution,
    });
    expect(requested().url).toBe("http://localhost:5080/v1/geocode/approximate-area?lang=en");
    // Cancelled when the chip goes, or after the time limit.
    chip.abort("chip gone");
    expect(requested().init.signal?.reason).toBe("chip gone");
  });

  it("answers no approximate area when the IP is unknown or outside Bengaluru", async () => {
    fetchMock.mockResolvedValue(json(200, { locality: null, attribution: null }));

    expect(await getApproximateArea("kn", new AbortController().signal)).toBeNull();
  });

  it.each([
    ["no locality", { attribution: null }],
    ["a locality that isn't an object", { locality: "Koramangala", attribution: null }],
    ["a locality that is a list", { locality: [], attribution: null }],
    [
      "a locality with no centroid",
      { locality: { ...koramangala, centroid: null }, attribution: null },
    ],
    ["an attribution that isn't text", { locality: koramangala, attribution: 7 }],
    ["JSON null", null],
  ])("fails on an answer with %s, for the chip to report (CS-17)", async (_, answer) => {
    fetchMock.mockResolvedValue(json(200, answer));

    await expect(getApproximateArea("en", new AbortController().signal)).rejects.toThrow(
      "/v1/geocode/approximate-area answered an unexpected shape",
    );
  });

  it("fails on an error answer, naming the endpoint and status", async () => {
    fetchMock.mockResolvedValue(json(429, { code: "rate_limited" }));

    await expect(getApproximateArea("en", new AbortController().signal)).rejects.toThrow(
      "/v1/geocode/approximate-area answered 429",
    );
  });
});
