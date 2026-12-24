import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { getCategories } from "../api";
import { releaseId } from "./release";
import { reportFault, startPage, startReporting, stopReporting } from "./report";
import { apiFetch, forgetSteps, notePage } from "./steps";
import { reportUnreadable } from "./unreadable";

// ST-088 design §3, §4 (DEC-080): what leaves the browser when something fails, and how often.

const auth = vi.hoisted(() => ({ currentAccessToken: vi.fn<() => string | null>(() => null) }));
vi.mock("@/lib/auth", () => auth);

const HASH = "191ea19310c942e3";
const ID = "0193b000-0000-7000-8000-0000000000aa";
const fetchMock = vi.fn<typeof fetch>();
let isOnline = true;

function ours(message = "offers is not defined", column = 1) {
  const error = new ReferenceError(message);
  error.stack = `at a (${window.location.origin}/_next/static/chunks/1139-${HASH}.js:1:${column})`;
  return error;
}
const bodies = () =>
  fetchMock.mock.calls
    .filter(([url]) => String(url).endsWith("/v1/events/client-error"))
    .map(([, init]) => JSON.parse(init?.body as string) as Record<string, unknown>);

beforeEach(() => {
  vi.useFakeTimers();
  vi.stubGlobal("fetch", fetchMock);
  fetchMock.mockResolvedValue(new Response(null, { status: 202 }));
  isOnline = true;
  vi.spyOn(navigator, "onLine", "get").mockImplementation(() => isOnline);
  window.history.replaceState(null, "", "/en/b/meera-tailors?q=98450");
  document.documentElement.lang = "en";
  startReporting();
});
afterEach(() => {
  stopReporting();
  forgetSteps();
  fetchMock.mockReset();
  auth.currentAccessToken.mockReturnValue(null);
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe("reportFault", () => {
  it("sends what helps, without a cookie, a token, an address or the message", async () => {
    notePage("/en");
    fetchMock.mockResolvedValueOnce(
      new Response(null, { status: 503, headers: { "X-Correlation-Id": ID } }),
    );
    await apiFetch("http://api.test/v1/search?q=98450");
    auth.currentAccessToken.mockReturnValue("a.secret.token");
    vi.advanceTimersByTime(2_000);
    reportFault("script", ours());
    expect(bodies()).toEqual([
      {
        kind: "script",
        route: "/[locale]/b/[branchPath]",
        release: "local",
        name: "ReferenceError",
        problem: "not-defined",
        symbol: "offers",
        frames: [{ file: `chunks/1139-${HASH}.js`, line: 1, column: 1 }],
        correlationId: ID,
        steps: [
          { kind: "page", what: "/[locale]", secondsBefore: 2 },
          { kind: "call", what: "/v1/search", status: 503, secondsBefore: 2 },
        ],
        screen: "large",
        locale: "en",
        isOnline: true,
        isSignedIn: true,
      },
    ]);
    const [url, init] = fetchMock.mock.lastCall as [string, RequestInit];
    expect(url).toBe("http://localhost:5080/v1/events/client-error");
    expect(init).toMatchObject({ method: "POST", keepalive: true, credentials: "omit" });
    expect(init.headers).toEqual({ "Content-Type": "application/json" });
    expect(JSON.stringify(init)).not.toMatch(/98450|meera|secret/);
  });

  it.each([
    [500, "small"],
    [800, "medium"],
    [1200, "large"],
  ])("a window of %i is %s", (width, screen) => {
    vi.stubGlobal("innerWidth", width);
    document.documentElement.lang = "fr";
    reportFault("script", ours());
    expect(bodies()[0]).toMatchObject({ screen });
    expect(bodies()[0]).not.toHaveProperty("locale");
  });

  it("tells the same fault once on a page, five in all, and again on another page", () => {
    for (let time = 0; time < 3; time++) reportFault("script", ours());
    expect(bodies()).toHaveLength(1);
    for (let column = 2; column < 9; column++) reportFault("script", ours(undefined, column));
    expect(bodies()).toHaveLength(5);
    startPage();
    reportFault("script", ours());
    expect(bodies()).toHaveLength(6);
  });

  it("leaves out what isn't ours, what the server told, a call given up and an offline page", () => {
    reportFault("script", new Error("from an extension"));
    reportFault("promise", "98450");
    reportFault("render", Object.assign(ours(), { digest: "123" }));
    reportFault("promise", Object.assign(ours(), { name: "AbortError" }));
    isOnline = false;
    reportFault("script", ours());
    expect(bodies()).toEqual([]);
  });

  it("leaves out a word that is typed on the page now", () => {
    const field = document.createElement("input");
    field.value = "offers near me";
    document.body.append(field);
    reportFault("script", ours());
    field.remove();
    expect(bodies()[0]).toMatchObject({ problem: "not-defined" });
    expect(bodies()[0]).not.toHaveProperty("symbol");
  });

  it("tells a page that failed even when no place in it is ours", () => {
    reportFault("render", new Error("anything"));
    expect(bodies()).toHaveLength(1);
  });

  it("never fails the page: not when sending throws, is refused, or a field can't be read", async () => {
    fetchMock.mockImplementationOnce(() => {
      throw new TypeError("keepalive");
    });
    expect(() => reportFault("script", ours())).not.toThrow();
    const refused = Promise.reject(new TypeError("Failed to fetch"));
    // Looked at itself: a mock that returns a rejected promise handles it, so nothing would fail.
    const caught = vi.spyOn(refused, "catch");
    vi.stubGlobal("fetch", () => refused);
    expect(() => reportFault("script", ours(undefined, 2))).not.toThrow();
    expect(caught).toHaveBeenCalledOnce();
    await expect(caught.mock.results[0]?.value).resolves.toBeUndefined();
  });

  it("is silent until the page's watcher starts and after it stops", () => {
    stopReporting();
    reportFault("script", ours());
    reportUnreadable("search");
    expect(bodies()).toEqual([]);
  });
});

describe("reportUnreadable", () => {
  it("says which answer couldn't be read", () => {
    reportUnreadable("search");
    expect(bodies()).toEqual([
      expect.objectContaining({ kind: "unreadable-answer", code: "search", name: "other" }),
    ]);
  });
});

describe("a read of ours that failed", () => {
  it("is a step of the browser's, not a fault of the web server's", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 503 }));
    expect(await getCategories("en")).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Category request failed", 503);
    expect(warn).not.toHaveBeenCalledWith("Web server fault", expect.anything());
    reportFault("script", ours());
    expect(bodies()[0]).toMatchObject({ steps: [{ what: "/v1/categories", status: 503 }] });
  });
});

describe("releaseId", () => {
  it("is a whole commit, or local", () => {
    const commit = "0123456789abcdef0123456789abcdef01234567";
    expect(releaseId(commit)).toBe(commit);
    expect(releaseId("98450 12345")).toBe("local");
    expect(releaseId(undefined)).toBe("local");
  });
});
