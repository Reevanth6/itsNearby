import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-042 (design §2, §6; architect review §11; security review S-1, S-2): guest reads on the
// server.
type ServerApi = typeof import("./server-api");

const API = "http://localhost:5080";

/**
 * A stand-in for Next's data cache: one entry per key, thrown results not kept, and an entry past
 * `revalidate` answered as it is, whatever its age, while the work runs behind it, like
 * unstable_cache (Next 15, `unstable-cache.js`: "return stale immediately"; BUG-023).
 */
const cacheEntries = new Map<string, { value: unknown; storedAt: number }>();
const cacheOptions: unknown[] = [];
let requestHeaders: Headers;
let serverApi: ServerApi;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

vi.mock("next/cache", () => ({
  unstable_cache:
    (work: () => Promise<unknown>, keyParts: string[], options: { revalidate: number }) =>
    async () => {
      cacheOptions.push(options);
      const key = keyParts.join("|");
      const refresh = async () =>
        void cacheEntries.set(key, { value: await work(), storedAt: Date.now() });
      const entry = cacheEntries.get(key);
      if (entry === undefined) await refresh();
      else if (Date.now() - entry.storedAt >= options.revalidate * 1000)
        void refresh().catch(() => undefined);
      return (entry ?? cacheEntries.get(key))!.value;
    },
}));
vi.mock("next/headers", () => ({ headers: async () => requestHeaders }));

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

const branchRead = {
  path: "/v1/branches/0193b000-0000-7000-8000-0000000000aa",
  params: { lang: "kn" },
  tags: ["branch:0193b000-0000-7000-8000-0000000000aa"],
  isNotFoundAnAnswer: true,
};

function sentHeaders(index = 0): Record<string, string> {
  return fetchMock.mock.calls[index][1]!.headers as Record<string, string>;
}

beforeEach(async () => {
  cacheEntries.clear();
  cacheOptions.length = 0;
  requestHeaders = new Headers();
  vi.stubEnv("WEB_CLIENT_IP_HEADER", "cf-connecting-ip");
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  vi.spyOn(console, "warn").mockImplementation(() => undefined);
  serverApi = await import("./server-api");
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
});

describe("guest reads", () => {
  it("reads once per URL for every visitor, charging the one who missed the cache", async () => {
    fetchMock.mockResolvedValue(json(200, { id: "b-1" }));
    requestHeaders = new Headers({ "cf-connecting-ip": "203.0.113.7" });
    const first = await serverApi.guestRead(branchRead);
    requestHeaders = new Headers({ "cf-connecting-ip": "198.51.100.9" });
    const second = await serverApi.guestRead(branchRead);

    expect(first).toEqual({ status: "found", value: { id: "b-1" } });
    expect(second).toEqual(first);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock.mock.calls[0][0]).toBe(`${API}${branchRead.path}?lang=kn`);
    expect(sentHeaders()).toEqual({ "X-Forwarded-For": "203.0.113.7" });
    expect(cacheOptions[0]).toEqual({ revalidate: 300, tags: branchRead.tags });
  });

  it("never sends a token or a cookie and skips fetch's own cache (S-1)", async () => {
    fetchMock.mockResolvedValue(json(200, {}));

    await serverApi.guestRead(branchRead);

    const init = fetchMock.mock.calls[0][1]!;
    expect(init.cache).toBe("no-store");
    expect(init.credentials).toBeUndefined();
    expect(Object.keys(sentHeaders())).not.toContain("Authorization");
  });

  it("answers notFound for a single item's 404", async () => {
    fetchMock.mockResolvedValue(json(404, { code: "not_found" }));

    expect(await serverApi.guestRead(branchRead)).toEqual({ status: "notFound" });
    expect(console.warn).not.toHaveBeenCalled();
  });

  it("keeps no 404, so made-up ids fill no cache (ST-066 S-7)", async () => {
    fetchMock.mockResolvedValueOnce(json(404, {})).mockResolvedValueOnce(json(200, { id: "b" }));
    expect(await serverApi.guestRead(branchRead)).toEqual({ status: "notFound" });
    expect(cacheEntries.size).toBe(0);
    expect(await serverApi.guestRead(branchRead)).toMatchObject({ status: "found" });
  });

  it("says a visitor is over the API's limit once a minute, with how often (ST-066 S-13)", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    // A minute no other test has reached: the count is the process's.
    vi.setSystemTime("2030-01-01T00:00:00Z");
    fetchMock.mockImplementation(async () => json(429, {}));
    const ask = () => serverApi.guestRead(branchRead);
    for (let time = 0; time < 100; time += 1)
      expect(await ask()).toEqual({ status: "unavailable" });
    expect(vi.mocked(console.warn).mock.calls).toEqual([["Guest reads over the API's limit", 1]]);
    vi.advanceTimersByTime(60_000);
    await ask();
    expect(console.warn).toHaveBeenLastCalledWith("Guest reads over the API's limit", 100);
    expect(console.warn).toHaveBeenCalledTimes(2);
  });

  it("treats a list's 404 as a broken API", async () => {
    fetchMock.mockResolvedValue(json(404, {}));

    const answer = await serverApi.guestRead({
      path: "/v1/sitemap/category-localities",
      tags: [],
      isNotFoundAnAnswer: false,
    });

    expect(answer).toEqual({ status: "unavailable" });
    expect(fetchMock.mock.calls[0][0]).toBe(`${API}/v1/sitemap/category-localities`);
  });

  it("keeps no unavailable answer: the next request asks again", async () => {
    fetchMock
      .mockResolvedValueOnce(json(503, {}))
      .mockRejectedValueOnce(new TypeError("unreachable"));
    fetchMock.mockResolvedValueOnce(json(200, { id: "b-1" }));

    expect(await serverApi.guestRead(branchRead)).toEqual({ status: "unavailable" });
    expect(await serverApi.guestRead(branchRead)).toEqual({ status: "unavailable" });
    expect(await serverApi.guestRead(branchRead)).toEqual({
      status: "found",
      value: { id: "b-1" },
    });
    expect(console.warn).toHaveBeenCalledWith("Guest read failed", branchRead.path, "status 503");
  });
});

// BUG-023, DEC-041: a page is at most 5 minutes old, however long nobody asked for it.
// Security scan 2026-12-26: a read that carries a visitor's words is kept in no cache, and is
// charged to the visitor who typed them.
describe("a search within categories", () => {
  const plumbing = { id: "c-1", name: "Plumbing" };

  it("asks the API each time, in no cache, with the visitor's address", async () => {
    fetchMock.mockImplementation(async () => json(200, { items: [plumbing] }));
    requestHeaders = new Headers({ "cf-connecting-ip": "203.0.113.7" });
    const first = await serverApi.searchCategories("kn", "ನಲ್ಲಿ", "HOME_SERVICES");
    requestHeaders = new Headers({ "cf-connecting-ip": "198.51.100.9" });
    const second = await serverApi.searchCategories("kn", "ನಲ್ಲಿ", "HOME_SERVICES");

    expect(first).toEqual({ status: "found", value: [plumbing] });
    expect(second).toEqual(first);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(fetchMock.mock.calls[0][0]).toBe(
      `${API}/v1/categories?lang=kn&q=${encodeURIComponent("ನಲ್ಲಿ")}&cluster=HOME_SERVICES`,
    );
    expect(fetchMock.mock.calls[0][1]!.cache).toBe("no-store");
    expect(fetchMock.mock.calls[0][1]!.next).toBeUndefined();
    expect([sentHeaders(0), sentHeaders(1)]).toEqual([
      { "X-Forwarded-For": "203.0.113.7" },
      { "X-Forwarded-For": "198.51.100.9" },
    ]);
    expect(cacheEntries.size).toBe(0);
    expect(cacheOptions).toEqual([]);
  });

  it("leaves the cluster out when the search isn't within one", async () => {
    fetchMock.mockResolvedValue(json(200, { items: [] }));

    expect(await serverApi.searchCategories("en", "plumb", undefined)).toEqual({
      status: "found",
      value: [],
    });
    expect(fetchMock.mock.calls[0][0]).toBe(`${API}/v1/categories?lang=en&q=plumb`);
  });

  it("is unavailable, with a trace, when the API fails or the list is a 404", async () => {
    fetchMock.mockResolvedValueOnce(json(500, {})).mockResolvedValueOnce(json(404, {}));

    expect(await serverApi.searchCategories("en", "plumb", undefined)).toEqual({
      status: "unavailable",
    });
    expect(await serverApi.searchCategories("en", "plumb", undefined)).toEqual({
      status: "unavailable",
    });
    expect(console.warn).toHaveBeenCalledWith("Guest read failed", "/v1/categories", "status 500");
    expect(console.warn).toHaveBeenCalledWith("Guest read failed", "/v1/categories", "status 404");
  });

  it("counts a visitor over the API's limit as theirs, not as a fault", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime("2031-01-01T00:00:00Z");
    fetchMock.mockImplementation(async () => json(429, {}));

    expect(await serverApi.searchCategories("en", "plumb", undefined)).toEqual({
      status: "unavailable",
    });
    expect(vi.mocked(console.warn).mock.calls).toEqual([["Guest reads over the API's limit", 1]]);
  });
});

describe("a single item read without the cache", () => {
  it("answers notFound for its 404", async () => {
    fetchMock.mockResolvedValue(json(404, {}));

    expect(
      await serverApi.guestReadUncached({ path: "/v1/categories/x", isNotFoundAnAnswer: true }),
    ).toEqual({ status: "notFound" });
    expect(fetchMock.mock.calls[0][0]).toBe(`${API}/v1/categories/x`);
  });
});

describe("an answer past its 5 minutes", () => {
  const MINUTE = 60_000;
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"] });
    fetchMock.mockResolvedValueOnce(json(200, { price: 2499 }));
  });

  it("is still the cached one just before, read once", async () => {
    await serverApi.guestRead(branchRead);
    vi.advanceTimersByTime(5 * MINUTE - 1);
    expect(await serverApi.guestRead(branchRead)).toEqual({
      status: "found",
      value: { price: 2499 },
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("is read again, once, before the first visitor sees it", async () => {
    await serverApi.guestRead(branchRead);
    vi.advanceTimersByTime(14 * 24 * 60 * MINUTE);
    fetchMock.mockImplementation(async () => json(200, { price: 1999 }));
    const now = { status: "found", value: { price: 1999 } };
    expect(await serverApi.guestRead(branchRead)).toEqual(now);
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(await serverApi.guestRead(branchRead)).toEqual(now);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it("says not found at once for what was removed meanwhile", async () => {
    await serverApi.guestRead(branchRead);
    vi.advanceTimersByTime(5 * MINUTE);
    fetchMock.mockImplementation(async () => json(404, {}));
    expect(await serverApi.guestRead(branchRead)).toEqual({ status: "notFound" });
  });

  it("is unavailable, never old, when the API doesn't answer", async () => {
    await serverApi.guestRead(branchRead);
    vi.advanceTimersByTime(5 * MINUTE);
    fetchMock.mockImplementation(async () => json(503, {}));
    expect(await serverApi.guestRead(branchRead)).toEqual({ status: "unavailable" });
  });
});

describe("the visitor's address (S-2)", () => {
  it("is never taken from a client's X-Forwarded-For", async () => {
    requestHeaders = new Headers({ "x-forwarded-for": "10.0.0.1" });

    expect(await serverApi.visitorAddress()).toBeNull();
  });

  it.each([undefined, "", "  "])(
    "is not forwarded without the edge header setting (%j)",
    async (setting) => {
      vi.stubEnv("WEB_CLIENT_IP_HEADER", setting);
      requestHeaders = new Headers({
        "cf-connecting-ip": "203.0.113.7",
        "x-forwarded-for": "203.0.113.8",
        "x-real-ip": "203.0.113.9",
      });

      expect(await serverApi.visitorAddress()).toBeNull();
    },
  );

  it.each(["", "not-an-address", "203.0.113.7, 10.0.0.1"])(
    "is null for an edge value of %j",
    async (value) => {
      requestHeaders = new Headers({ "cf-connecting-ip": value });

      expect(await serverApi.visitorAddress()).toBeNull();
    },
  );

  it.each(["203.0.113.7", "2001:db8::1"])("is the edge's %s", async (address) => {
    requestHeaders = new Headers({ "cf-connecting-ip": ` ${address} ` });

    expect(await serverApi.visitorAddress()).toBe(address);
  });

  it("is null when the request has no edge header", async () => {
    expect(await serverApi.visitorAddress()).toBeNull();
  });
});
