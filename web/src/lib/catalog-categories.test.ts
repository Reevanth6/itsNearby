import { afterEach, describe, expect, it, vi } from "vitest";
import { readCategoryFacts } from "./catalog-categories";

const limit = vi.hoisted(() => ({ ms: 0 }));
vi.mock("./timeout", () => ({
  timeoutSignal: (ms: number) => {
    limit.ms = ms;
    return new AbortController().signal;
  },
}));

const profile = { isDirectoryOnly: false, isRestricted: false, isStockTracked: true };

function answer(response: Response) {
  const fetchMock = vi.fn().mockResolvedValue(response);
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

describe("readCategoryFacts (D-E8)", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("reads the category's name in the page's language, within the time limit", async () => {
    const fetchMock = answer(json({ name: "ಫ್ಯಾನ್", profile }));

    const facts = await readCategoryFacts("c 1", "kn");

    expect(facts).toEqual({ status: "found", name: "ಫ್ಯಾನ್", takesOffers: true });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5080/v1/categories/c%201?lang=kn", {
      signal: expect.any(AbortSignal),
    });
    expect(limit.ms).toBe(5_000);
  });

  it.each([
    ["directory-only", { ...profile, isDirectoryOnly: true }],
    ["restricted", { ...profile, isRestricted: true }],
  ])("says a %s category takes no offers", async (_, closedProfile) => {
    answer(json({ name: "Fans", profile: closedProfile }));

    expect(await readCategoryFacts("c1", "en")).toEqual({
      status: "found",
      name: "Fans",
      takesOffers: false,
    });
  });

  it("says a hidden category (404) is gone", async () => {
    answer(json({ code: "not_found" }, 404));

    expect(await readCategoryFacts("c1", "en")).toEqual({ status: "gone" });
  });

  it.each([
    ["an error status", json({}, 503)],
    ["no object", json([])],
    ["null", json(null)],
    ["no name", json({ profile })],
    ["no profile", json({ name: "Fans" })],
    ["a null profile", json({ name: "Fans", profile: null })],
    ["no directory flag", json({ name: "Fans", profile: { isRestricted: false } })],
    ["no restricted flag", json({ name: "Fans", profile: { isDirectoryOnly: false } })],
  ])("treats %s as unavailable", async (_, response) => {
    answer(response);

    expect(await readCategoryFacts("c1", "en")).toEqual({ status: "unavailable" });
  });

  it("treats an unreachable API as unavailable", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("fetch failed")));

    expect(await readCategoryFacts("c1", "en")).toEqual({ status: "unavailable" });
  });
});
