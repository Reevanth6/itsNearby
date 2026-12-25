// @vitest-environment node
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  apiBaseUrl,
  DEFAULT_API_BASE_URL,
  getCategories,
  getCategory,
  getClusters,
  type Category,
  type CategoryDetail,
  type Cluster,
} from "./api";

const plumbing: Category = {
  id: "0193b000-0000-7000-8000-000000000011",
  slug: "plumbing",
  name: "Plumbing",
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  hasChildren: false,
  iconUrl: null,
};

const homeServices: Cluster = { code: "HOME_SERVICES", name: "Home services", isRestricted: false };

const homeServicesId = "0193b000-0000-7000-8000-000000000001";

const plumbingDetail: CategoryDetail = {
  id: plumbing.id,
  slug: "plumbing",
  name: "Plumbing",
  description: null,
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  parentId: homeServicesId,
  ancestors: [{ id: homeServicesId, slug: "home-services", name: "Home services" }],
  attributes: [],
};

// Each request has the limit's signal: here one the tests end themselves.
const limit = vi.hoisted(() => ({ controller: new AbortController(), ms: 0 }));
vi.mock("./timeout", () => ({
  timeoutSignal: (ms: number) => {
    limit.ms = ms;
    return limit.controller.signal;
  },
}));

const cached = { next: { revalidate: 300 }, signal: expect.any(AbortSignal) };

function answer(response: Response) {
  const fetchMock = vi.fn().mockResolvedValue(response);
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

describe("api client", () => {
  beforeEach(() => {
    limit.controller = new AbortController();
  });
  afterEach(() => {
    vi.unstubAllEnvs();
    vi.unstubAllGlobals();
  });

  it("uses the configured API base URL", () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.itsnearby.example");
    vi.stubEnv("WEB_SERVER_API_BASE_URL", undefined);

    expect(apiBaseUrl()).toBe("https://api.itsnearby.example");
  });

  it("prefers the server's own API address when one is set (BUG-017)", () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", "https://api.itsnearby.example");
    vi.stubEnv("WEB_SERVER_API_BASE_URL", "http://localhost:5999");

    expect(apiBaseUrl()).toBe("http://localhost:5999");
  });

  it("falls back to the local API when no base URL is configured", () => {
    vi.stubEnv("NEXT_PUBLIC_API_BASE_URL", undefined);
    vi.stubEnv("WEB_SERVER_API_BASE_URL", undefined);

    expect(apiBaseUrl()).toBe(DEFAULT_API_BASE_URL);
  });

  it("requests root categories in the given language with a 5 minute cache", async () => {
    const fetchMock = answer(Response.json({ items: [plumbing] }));

    expect(await getCategories("kn")).toEqual({ status: "found", value: [plumbing] });
    expect(fetchMock).toHaveBeenCalledWith(`${apiBaseUrl()}/v1/categories?lang=kn`, cached);
  });

  it("passes only the filters that are set, encoded", async () => {
    const fetchMock = answer(Response.json({ items: [plumbing] }));

    await getCategories("en", { q: "tap & pipe", cluster: "HOME_SERVICES", parentId: undefined });

    expect(fetchMock).toHaveBeenCalledWith(
      `${apiBaseUrl()}/v1/categories?lang=en&q=tap+%26+pipe&cluster=HOME_SERVICES`,
      cached,
    );
  });

  it("asks for a category's children", async () => {
    const fetchMock = answer(Response.json({ items: [] }));

    expect(await getCategories("en", { parentId: homeServicesId })).toEqual({
      status: "found",
      value: [],
    });
    expect(fetchMock).toHaveBeenCalledWith(
      `${apiBaseUrl()}/v1/categories?lang=en&parentId=${homeServicesId}`,
      cached,
    );
  });

  it("reports categories unavailable and logs the status on an error answer", async () => {
    answer(new Response("down", { status: 503 }));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getCategories("en")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Category request failed", 503);
  });

  it("reports categories unavailable and logs a warning when the API is unreachable", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("fetch failed")));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getCategories("en")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Category request failed", expect.any(TypeError));
  });

  it("takes a 404 for a list as a broken API, not as an empty answer", async () => {
    answer(new Response(null, { status: 404 }));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getClusters("en", { shortcuts: false })).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Cluster request failed", 404);
  });

  it("requests the clusters that have categories", async () => {
    const fetchMock = answer(Response.json({ items: [homeServices] }));

    expect(await getClusters("kn", { shortcuts: false })).toEqual({
      status: "found",
      value: [homeServices],
    });
    expect(fetchMock).toHaveBeenCalledWith(`${apiBaseUrl()}/v1/category-clusters?lang=kn`, cached);
  });

  it("requests only the home shortcuts (DEC-011)", async () => {
    const fetchMock = answer(Response.json({ items: [homeServices] }));

    await getClusters("en", { shortcuts: true });

    expect(fetchMock).toHaveBeenCalledWith(
      `${apiBaseUrl()}/v1/category-clusters?lang=en&shortcuts=true`,
      cached,
    );
  });

  it("reads one category with its breadcrumb", async () => {
    const fetchMock = answer(Response.json(plumbingDetail));

    expect(await getCategory(plumbing.id, "kn")).toEqual({
      status: "found",
      value: plumbingDetail,
    });
    expect(fetchMock).toHaveBeenCalledWith(
      `${apiBaseUrl()}/v1/categories/${plumbing.id}?lang=kn`,
      cached,
    );
  });

  it("reports an unknown category as not found, without a warning", async () => {
    answer(new Response(null, { status: 404 }));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getCategory(plumbing.id, "en")).toEqual({ status: "notFound" });
    expect(warn).not.toHaveBeenCalled();
  });

  it("keeps a category id inside its path segment", async () => {
    const fetchMock = answer(new Response(null, { status: 404 }));

    await getCategory("../admin?x=1", "en");

    expect(fetchMock).toHaveBeenCalledWith(
      `${apiBaseUrl()}/v1/categories/..%2Fadmin%3Fx%3D1?lang=en`,
      cached,
    );
  });

  it("gives a request up after 5 s, and the page then says it couldn't load", async () => {
    const neverAnswers = (_url: string, init: RequestInit) =>
      new Promise<Response>((_resolve, reject) => {
        init.signal?.addEventListener("abort", () => reject(init.signal?.reason));
      });
    vi.stubGlobal("fetch", vi.fn(neverAnswers));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});

    const lookup = getClusters("en", { shortcuts: true });
    limit.controller.abort(new DOMException("The request took too long", "TimeoutError"));

    expect(await lookup).toEqual({ status: "unavailable" });
    expect(limit.ms).toBe(5_000);
    expect(warn).toHaveBeenCalledWith("Cluster request failed", expect.any(DOMException));
  });

  it("reports a category unavailable when the API fails", async () => {
    answer(new Response("down", { status: 500 }));
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    expect(await getCategory(plumbing.id, "en")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Category request failed", 500);
  });
});
