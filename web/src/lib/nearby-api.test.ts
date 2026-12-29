import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fetchNearby } from "./nearby-api";

// ST-119 (API-20.5, ENG-01): what the home asks for, and which answers it leaves out.

const shop = {
  resultKind: "PROVIDER",
  branchId: "0193b000-0000-7000-8000-0000000000bb",
  name: "Ravi Electricals",
  locationType: "STOREFRONT",
  distanceKm: 0.4,
  localityName: "Indiranagar",
  categories: [],
  isVerifiedProvider: true,
  managementStatus: "MANAGED",
};
const fetchMock = vi.fn<(url: string, init: RequestInit) => Promise<Response>>();
const near = (signal = new AbortController().signal) =>
  fetchNearby({ lat: 12.97849, lon: 77.64081 }, "kn", signal);

beforeEach(() => {
  fetchMock.mockReset();
  vi.stubGlobal("fetch", fetchMock);
  vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.unstubAllGlobals());

describe("GET /v1/discovery/home (API-20.5)", () => {
  it("asks from the point, rounded to 3 decimals, and answers the cards", async () => {
    fetchMock.mockResolvedValue(Response.json({ nearby: [shop] }));

    const cards = await near();

    const url = new URL(fetchMock.mock.calls[0][0]);
    expect(url.pathname).toBe("/v1/discovery/home");
    expect(Object.fromEntries(url.searchParams)).toEqual({
      lat: "12.978",
      lon: "77.641",
      lang: "kn",
    });
    expect(cards).toMatchObject([{ name: "Ravi Electricals", localityName: "Indiranagar" }]);
  });

  it("answers no cards when there is no business near", async () => {
    fetchMock.mockResolvedValue(Response.json({ nearby: [] }));

    await expect(near()).resolves.toEqual([]);
  });

  it("throws on an error status", async () => {
    fetchMock.mockResolvedValue(Response.json({ code: "dependency_unavailable" }, { status: 503 }));

    await expect(near()).rejects.toThrow("/v1/discovery/home answered 503");
  });

  it.each([
    ["nothing", null],
    ["no list", { nearby: "none" }],
    ["only cards of another shape", { nearby: [{ resultKind: "PROVIDER" }] }],
  ])("throws on %s, which isn't the same as no business near", async (_, answer) => {
    fetchMock.mockResolvedValue(Response.json(answer));

    await expect(near()).rejects.toThrow("/v1/discovery/home answered an unexpected shape");
  });

  it("ends when the page no longer wants the answer", async () => {
    const page = new AbortController();
    fetchMock.mockImplementation(
      (_, { signal }) =>
        new Promise((_resolve, reject) =>
          signal!.addEventListener("abort", () => reject(new DOMException("Gone", "AbortError"))),
        ),
    );

    const answer = near(page.signal);
    page.abort();

    // At once, not when the time limit ends it.
    expect(fetchMock.mock.calls[0][1].signal!.aborted).toBe(true);
    await expect(answer).rejects.toThrow("Gone");
  });
});
