// @vitest-environment node
import { afterEach, describe, expect, it, vi } from "vitest";
import { apiBaseUrl, DEFAULT_API_BASE_URL, getCategories, type Category } from "./api";

const plumbing: Category = {
  id: "0193b000-0000-7000-8000-000000000011",
  slug: "plumbing",
  name: "Plumbing",
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  hasChildren: false,
  iconUrl: null,
};

describe("api client", () => {
  afterEach(() => {
    vi.unstubAllEnvs();
    vi.unstubAllGlobals();
  });

  it("uses the configured API base URL", () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.itsnearby.example");

    expect(apiBaseUrl()).toBe("https://api.itsnearby.example");
  });

  it("falls back to the local API when no base URL is configured", () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", undefined);

    expect(apiBaseUrl()).toBe(DEFAULT_API_BASE_URL);
  });

  it("requests categories in the given language with a 5 minute cache", async () => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json({ items: [plumbing] }));
    vi.stubGlobal("fetch", fetchMock);

    const categories = await getCategories("kn");

    expect(categories).toEqual([plumbing]);
    expect(fetchMock).toHaveBeenCalledWith(`${apiBaseUrl()}/v1/categories?lang=kn`, {
      next: { revalidate: 300 },
    });
  });

  it("returns no categories and logs the status when the API answers with an error", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response("down", { status: 503 })));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getCategories("en")).toEqual([]);
    expect(warn).toHaveBeenCalledWith("Category request failed", 503);
  });

  it("returns no categories and logs a warning when the API is unreachable", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("fetch failed")));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getCategories("en")).toEqual([]);
    expect(warn).toHaveBeenCalledWith("Category request failed", expect.any(TypeError));
  });
});
