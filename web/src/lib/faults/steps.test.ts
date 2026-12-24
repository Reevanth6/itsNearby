import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { apiFetch, forgetSteps, notePage, recentFailedCall, stepsNow } from "./steps";

// ST-088 design §3 (DEC-080): what happened before a fault, by templates, in memory only.

const ID = "0193b000-0000-7000-8000-0000000000aa";
const fetchMock = vi.fn<typeof fetch>();
const answer = (status: number, correlationId?: string) =>
  new Response(null, {
    status,
    headers: correlationId === undefined ? {} : { "X-Correlation-Id": correlationId },
  });

beforeEach(() => vi.stubGlobal("fetch", fetchMock));
afterEach(() => {
  forgetSteps();
  fetchMock.mockReset();
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe("steps", () => {
  it("notes a page and a call without what they held", async () => {
    notePage("/en/b/meera-tailors");
    fetchMock.mockResolvedValue(answer(200));
    await apiFetch(`http://api.test/v1/branches/${ID}/offers?q=98450`, { method: "GET" });
    expect(stepsNow().map(({ kind, what, status }) => [kind, what, status])).toEqual([
      ["page", "/[locale]/b/[branchPath]", undefined],
      ["call", "/v1/branches/{id}/offers", 200],
    ]);
    expect(fetchMock).toHaveBeenCalledWith(`http://api.test/v1/branches/${ID}/offers?q=98450`, {
      method: "GET",
    });
  });

  it("keeps the last ten", () => {
    for (let page = 0; page < 12; page++) notePage(page === 0 ? "/admin" : "/provider");
    expect(stepsNow()).toHaveLength(10);
    expect(stepsNow().some((step) => step.what === "/admin")).toBe(false);
  });

  it("remembers a failed call's correlation id for a minute", async () => {
    vi.useFakeTimers();
    fetchMock.mockResolvedValueOnce(answer(404, ID));
    await apiFetch("http://api.test/v1/me");
    expect(recentFailedCall(Date.now())).toBeNull();
    fetchMock.mockResolvedValueOnce(answer(503, "not an id"));
    await apiFetch("http://api.test/v1/me");
    expect(recentFailedCall(Date.now())).toBeNull();
    fetchMock.mockResolvedValueOnce(answer(503, ID));
    await apiFetch("http://api.test/v1/me");
    expect(recentFailedCall(Date.now() + 60_000)).toBe(ID);
    expect(recentFailedCall(Date.now() + 60_001)).toBeNull();
  });

  it("notes no answer and a timeout, throws them on, and leaves out a call given up", async () => {
    const failure = new TypeError("Failed to fetch");
    fetchMock.mockRejectedValue(failure);
    await expect(apiFetch("http://api.test/v1/me")).rejects.toBe(failure);

    const timedOut = new AbortController();
    timedOut.abort(new DOMException("", "TimeoutError"));
    await expect(apiFetch("http://api.test/v1/search", { signal: timedOut.signal })).rejects.toBe(
      failure,
    );
    const givenUp = new AbortController();
    givenUp.abort();
    await expect(apiFetch("http://api.test/v1/search", { signal: givenUp.signal })).rejects.toBe(
      failure,
    );
    expect(stepsNow().map(({ what, status }) => [what, status])).toEqual([
      ["/v1/me", 0],
      ["/v1/search", 0],
    ]);
  });

  it("is plain fetch on the server", async () => {
    vi.stubGlobal("window", undefined);
    fetchMock.mockResolvedValue(answer(200));
    await apiFetch("http://api.test/v1/me");
    expect(stepsNow()).toEqual([]);
  });
});
