import { beforeEach, describe, expect, it, vi } from "vitest";
import { searchAnswer } from "@/test/search";
import { fetchSearchPage, type SearchRequest } from "./search-api";
import { EMPTY_SEARCH } from "./search-url";

// ST-035 (DEC-026, DEC-009): a signed-in user's search carries their token, and is never sent as
// a guest's.

const auth = vi.hoisted(() => ({
  /** Runs when a token is asked for, for a test to do something meanwhile. */
  beforeToken: () => {},
  token: "token-1" as string | null,
  tokenError: null as Error | null,
  refreshed: "token-2" as string | null,
  refreshError: null as Error | null,
  refreshCount: 0,
  /** Runs when a refresh starts, for a test to do something meanwhile. */
  beforeRefresh: () => {},
}));
vi.mock("@/lib/auth", () => ({
  accessToken: () => {
    auth.beforeToken();
    return auth.tokenError === null ? Promise.resolve(auth.token) : Promise.reject(auth.tokenError);
  },
  refreshSession: () => {
    auth.refreshCount += 1;
    auth.beforeRefresh();
    if (auth.refreshError !== null) return Promise.reject(auth.refreshError);
    auth.token = auth.refreshed;
    return Promise.resolve(auth.refreshed);
  },
}));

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

const problem = (status: number, code: string, headers: Record<string, string> = {}) =>
  json(status, { type: "about:blank", status, code }, headers);

function requestAt(index: number): { url: string; headers: Record<string, string> } {
  const [url, init] = fetchMock.mock.calls[index];
  return { url: String(url), headers: init!.headers as Record<string, string> };
}

beforeEach(() => {
  Object.assign(auth, {
    beforeToken: () => {},
    token: "token-1",
    tokenError: null,
    refreshed: "token-2",
    refreshError: null,
    refreshCount: 0,
    beforeRefresh: () => {},
  });
  caller = new AbortController();
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
  return () => vi.unstubAllGlobals();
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

  it.each([
    ["the session ends", () => (auth.token = null)],
    ["the token can't be refreshed", () => (auth.tokenError = new Error("network"))],
  ])("rejects as aborted when the caller aborts and %s meanwhile", async (_case, fail) => {
    auth.beforeToken = () => {
      caller.abort();
      fail();
    };

    await expect(fetchSearchPage(signedInSearch, caller.signal)).rejects.toMatchObject({
      name: "AbortError",
    });
    expect(warn).not.toHaveBeenCalled();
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

  it("rejects when the caller aborts during the refresh, and doesn't ask again", async () => {
    fetchMock.mockResolvedValue(problem(401, "sign_in_required"));
    auth.beforeRefresh = () => caller.abort();

    await expect(fetchSearchPage(signedInSearch, caller.signal)).rejects.toMatchObject({
      name: "AbortError",
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("rejects when the refresh fails after the caller aborted: the abort is why", async () => {
    fetchMock.mockResolvedValue(problem(401, "sign_in_required"));
    auth.refreshError = new Error("network");
    auth.beforeRefresh = () => caller.abort();

    await expect(fetchSearchPage(signedInSearch, caller.signal)).rejects.toMatchObject({
      name: "AbortError",
    });
    expect(warn).not.toHaveBeenCalled();
  });

  it("a guest at 200 results is not refreshed: there is no session", async () => {
    fetchMock.mockResolvedValue(problem(401, "sign_in_required"));

    await fetchSearchPage(guestSearch, caller.signal);

    expect(auth.refreshCount).toBe(0);
  });
});
