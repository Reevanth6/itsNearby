import { beforeEach, describe, expect, it, vi } from "vitest";
import { offerCard, searchAnswer } from "@/test/search";
import { fetchSearchPage, searchApiQuery, type SearchRequest } from "./search-api";
import { EMPTY_SEARCH } from "./search-url";

// ST-035 (DEC-026): the browser calls API-20.1, and tells each refusal apart (03 §4.2, DEC-025).

const auth = vi.hoisted(() => ({
  token: "token-1" as string | null,
  tokenError: null as Error | null,
  refreshed: "token-2" as string | null,
  refreshError: null as Error | null,
  refreshCount: 0,
}));
vi.mock("@/lib/auth", () => ({
  accessToken: () =>
    auth.tokenError === null ? Promise.resolve(auth.token) : Promise.reject(auth.tokenError),
  refreshSession: () => {
    auth.refreshCount += 1;
    if (auth.refreshError !== null) return Promise.reject(auth.refreshError);
    auth.token = auth.refreshed;
    return Promise.resolve(auth.refreshed);
  },
}));

// The time limit is the test's, to end when it chooses.
const limit = vi.hoisted(() => ({ controller: new AbortController(), ms: 0 }));
vi.mock("@/lib/timeout", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/timeout")>()),
  timeoutSignal: (ms: number) => {
    limit.ms = ms;
    return limit.controller.signal;
  },
}));

const API = "http://localhost:5080";
const guestSearch: SearchRequest = {
  state: { ...EMPTY_SEARCH, q: "ceiling fan" },
  origin: { lat: 12.935, lon: 77.624 },
  lang: "en",
  cursor: null,
  limit: 20,
  isSignedIn: false,
};
const signedInSearch: SearchRequest = { ...guestSearch, isSignedIn: true };

let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;
let warn: ReturnType<typeof vi.spyOn>;
let caller: AbortController;

function json(status: number, body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", ...headers },
  });
}

/** A request that never answers: it ends only when its signal aborts, as `fetch` does. */
function untilAborted(_url: unknown, init?: RequestInit): Promise<Response> {
  const signal = init!.signal!;
  return new Promise((_resolve, reject) => {
    if (signal.aborted) reject(signal.reason);
    signal.addEventListener("abort", () => reject(signal.reason));
  });
}

const problem = (status: number, code: string, headers: Record<string, string> = {}) =>
  json(status, { type: "about:blank", status, code }, headers);

function requestAt(index: number): { url: string; headers: Record<string, string> } {
  const [url, init] = fetchMock.mock.calls[index];
  return { url: String(url), headers: init!.headers as Record<string, string> };
}

beforeEach(() => {
  Object.assign(auth, {
    token: "token-1",
    tokenError: null,
    refreshed: "token-2",
    refreshError: null,
    refreshCount: 0,
  });
  limit.controller = new AbortController();
  caller = new AbortController();
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
  return () => vi.unstubAllGlobals();
});

describe("what the API is asked (API-20.1)", () => {
  it("a guest's first page: the query, the point, the language and the page size", async () => {
    fetchMock.mockResolvedValue(json(200, searchAnswer()));

    const outcome = await fetchSearchPage(guestSearch, caller.signal);

    expect(outcome.status).toBe("answered");
    expect(requestAt(0)).toEqual({
      url: `${API}/v1/search?q=ceiling+fan&lat=12.935&lon=77.624&lang=en&limit=20`,
      headers: {},
    });
    expect(limit.ms).toBe(15_000);
  });

  it("every filter, the radius, the sort and the next page's cursor", () => {
    const query = searchApiQuery({
      state: {
        q: "fan",
        origin: { lat: 1, lon: 2 },
        radiusKm: 10,
        categoryId: "0193b000-0000-7000-8000-000000000200",
        priceTypes: ["FIXED", "STARTING_AT"],
        minPriceInr: 500,
        maxPriceInr: 2500,
        minRating: 4,
        sort: "DISTANCE",
      },
      origin: { lat: 12.972, lon: 77.595 },
      lang: "kn",
      cursor: "cursor-2",
      limit: 50,
      isSignedIn: false,
    });

    expect(query).toBe(
      "q=fan&lat=12.972&lon=77.595&radiusKm=10&lang=kn" +
        "&categoryId=0193b000-0000-7000-8000-000000000200&priceType=FIXED%2CSTARTING_AT" +
        "&minPrice=500&maxPrice=2500&minRating=4&sort=DISTANCE&cursor=cursor-2&limit=50",
    );
  });

  it("sends the origin given, not the URL's: an approximate area is a point (LOC-01.7)", () => {
    const fromApproximateArea = { ...guestSearch, origin: { lat: 12.97, lon: 77.75 } };

    expect(searchApiQuery(fromApproximateArea)).toBe(
      "q=ceiling+fan&lat=12.97&lon=77.75&lang=en&limit=20",
    );
    expect(searchApiQuery(fromApproximateArea)).not.toContain("localityId");
  });

  it("sends no origin when there is none, and no q for a category browse", () => {
    const browse = { ...EMPTY_SEARCH, categoryId: "0193b000-0000-7000-8000-000000000011" };

    expect(searchApiQuery({ ...guestSearch, state: browse, origin: null })).toBe(
      "lang=en&categoryId=0193b000-0000-7000-8000-000000000011&limit=20",
    );
  });

  it("a signed-in search carries the user's token", async () => {
    fetchMock.mockResolvedValue(json(200, searchAnswer()));

    await fetchSearchPage(signedInSearch, caller.signal);

    expect(requestAt(0).headers).toEqual({ Authorization: "Bearer token-1" });
  });
});

describe("what the page is told", () => {
  it("the page of an answer", async () => {
    fetchMock.mockResolvedValue(json(200, searchAnswer([offerCard()], { nextCursor: "next" })));

    const outcome = await fetchSearchPage(guestSearch, caller.signal);

    expect(outcome).toMatchObject({ status: "answered", page: { nextCursor: "next" } });
  });

  it.each([
    ["the API says", { "Retry-After": "7" }, 7],
    ["nothing says", {}, 5],
    ["the header isn't a number", { "Retry-After": "Fri, 11 Dec 2026 01:00:00 GMT" }, 5],
    ["the header is negative", { "Retry-After": "-3" }, 5],
  ])("503 is busy, to try again after what %s (DEC-025 item 2)", async (_case, headers, after) => {
    fetchMock.mockResolvedValue(problem(503, "dependency_unavailable", headers));

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual({
      status: "busy",
      retryAfterSeconds: after,
    });
  });

  it("429 is the address's limit, with its wait (UX-ST-07)", async () => {
    fetchMock.mockResolvedValue(problem(429, "rate_limited", { "Retry-After": "60" }));

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual({
      status: "rateLimited",
      retryAfterSeconds: 60,
    });
  });

  it.each([
    [401, "sign_in_required", { status: "signInRequired" }],
    [400, "invalid_cursor", { status: "invalidCursor" }],
    [400, "validation_failed", { status: "refused" }],
  ])("%i %s", async (status, code, outcome) => {
    fetchMock.mockResolvedValue(problem(status, code));

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual(outcome);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["an error", problem(500, "internal", { "X-Correlation-Id": "corr-1" }), "corr-1", "internal"],
    ["a 400 it has no answer to", problem(400, "conflict"), null, "conflict"],
    ["a 401 that isn't the depth cap", problem(401, "unauthenticated"), null, "unauthenticated"],
    ["a problem without a code", json(500, { status: 500 }), null, "unknown"],
    ["a problem that is JSON null", json(500, null), null, "unknown"],
  ])("%s is a failure with its correlation id (UX-ST-03)", async (_case, response, id, code) => {
    fetchMock.mockResolvedValue(response);

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: id,
    });
    expect(warn).toHaveBeenCalledWith("Search was refused", response.status, code);
  });

  it("an answer that isn't JSON is a failure", async () => {
    fetchMock.mockResolvedValue(new Response("<html>Bad gateway</html>", { status: 502 }));

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: null,
    });
    expect(warn).toHaveBeenCalledWith("Search answered something that isn't JSON", 502);
  });

  it("an answer of another shape is a failure, with its correlation id", async () => {
    fetchMock.mockResolvedValue(json(200, { results: "none" }, { "X-Correlation-Id": "corr-2" }));

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: "corr-2",
    });
  });

  it("an API that can't be reached is a failure", async () => {
    fetchMock.mockRejectedValue(new TypeError("Failed to fetch"));

    expect(await fetchSearchPage(guestSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: null,
    });
  });

  it("a search that takes over 15 s is a failure, not an abort", async () => {
    fetchMock.mockImplementation(untilAborted);

    const searching = fetchSearchPage(guestSearch, caller.signal);
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalled());
    limit.controller.abort(new DOMException("Timed out", "TimeoutError"));

    expect(await searching).toEqual({ status: "failed", correlationId: null });
  });

  it("rejects when the caller aborts: a newer search replaced it, nothing failed", async () => {
    fetchMock.mockImplementation(untilAborted);

    const searching = fetchSearchPage(guestSearch, caller.signal);
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalled());
    caller.abort();

    await expect(searching).rejects.toMatchObject({ name: "AbortError" });
    expect(warn).not.toHaveBeenCalled();
  });
});

describe("a signed-in search is never sent as a guest's", () => {
  it("is a failure when the session has ended", async () => {
    auth.token = null;

    expect(await fetchSearchPage(signedInSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: null,
    });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("is a failure when the token can't be refreshed", async () => {
    auth.tokenError = new Error("network");

    expect(await fetchSearchPage(signedInSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: null,
    });
    expect(fetchMock).not.toHaveBeenCalled();
  });
});

describe("a signed-in page answered as a guest's (an expired token, SRCH-X4)", () => {
  it("is asked for again once, with a new token", async () => {
    fetchMock
      .mockResolvedValueOnce(problem(401, "sign_in_required"))
      .mockResolvedValueOnce(json(200, searchAnswer()));

    const outcome = await fetchSearchPage(signedInSearch, caller.signal);

    expect(outcome.status).toBe("answered");
    expect(auth.refreshCount).toBe(1);
    expect(requestAt(1).headers).toEqual({ Authorization: "Bearer token-2" });
  });

  it("asks for sign-in when the new token is refused too", async () => {
    fetchMock.mockImplementation(() => Promise.resolve(problem(401, "sign_in_required")));

    expect(await fetchSearchPage(signedInSearch, caller.signal)).toEqual({
      status: "signInRequired",
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it("asks for sign-in when the session is gone", async () => {
    fetchMock.mockResolvedValue(problem(401, "sign_in_required"));
    auth.refreshed = null;

    expect(await fetchSearchPage(signedInSearch, caller.signal)).toEqual({
      status: "signInRequired",
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("is a failure when the refresh itself fails", async () => {
    fetchMock.mockResolvedValue(problem(401, "sign_in_required"));
    auth.refreshError = new Error("network");

    expect(await fetchSearchPage(signedInSearch, caller.signal)).toEqual({
      status: "failed",
      correlationId: null,
    });
    expect(warn).toHaveBeenCalledWith("Session refresh failed during a search", auth.refreshError);
  });

  it("a guest at 200 results is not refreshed: there is no session", async () => {
    fetchMock.mockResolvedValue(problem(401, "sign_in_required"));

    await fetchSearchPage(guestSearch, caller.signal);

    expect(auth.refreshCount).toBe(0);
  });
});
