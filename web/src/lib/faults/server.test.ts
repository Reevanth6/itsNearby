// @vitest-environment node
import { afterEach, beforeEach, describe, expect, it, vi, type MockInstance } from "vitest";
import { onRequestError, register } from "@/instrumentation";
import { forgetServerFaults, reportFailedRead, reportServerError } from "./server";
import { reportUnreadable } from "./unreadable";

// ST-088 design §4 (architect A-3): the web server's own faults go to Grafana directly, in shapes
// that hold no message, address or visitor.

const ID = "0193b000-0000-7000-8000-0000000000aa";
const fetchMock = vi.fn<typeof fetch>();
let warn: MockInstance<typeof console.warn>;
const lines = () =>
  warn.mock.calls
    .filter(([text]) => text === "Web server fault")
    .map(([, line]) => JSON.parse(line as string) as unknown);

beforeEach(() => {
  warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);
  vi.stubGlobal("fetch", fetchMock);
  fetchMock.mockResolvedValue(new Response(null, { status: 200 }));
});
afterEach(() => {
  forgetServerFaults();
  warn.mockRestore();
  fetchMock.mockReset();
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe("the web server's faults", () => {
  it("names the page by its template and leaves out a word of the address", async () => {
    const error = new TypeError("Cannot read properties of undefined (reading 'offers')");
    await onRequestError(
      error,
      { path: "/en/b/meera-98450", method: "GET", headers: {} },
      {
        routerKind: "App Router",
        routePath: "/[locale]/b/[branchPath]",
        routeType: "render",
        renderSource: "react-server-components",
        revalidateReason: undefined,
      },
    );
    reportServerError(error, "/en/search?q=offers", "/[locale]/search", "render");
    expect(lines()).toEqual([
      {
        kind: "server",
        route: "/[locale]/b/[branchPath]",
        name: "TypeError",
        problem: "read-of-undefined",
        symbol: "offers",
        during: "render",
      },
      {
        kind: "server",
        route: "/[locale]/search",
        name: "TypeError",
        problem: "read-of-undefined",
        during: "render",
      },
    ]);
  });

  it("reads a console page's path, and says unknown for one it doesn't know", () => {
    reportServerError("98450", "/%", "/(console)/admin/page", "something new");
    reportServerError(new Error("x"), "/", "/elsewhere", "route");
    expect(lines()).toEqual([
      { kind: "server", route: "/admin", name: "Error", during: "other" },
      { kind: "server", route: "unknown", name: "Error", during: "route" },
    ]);
  });

  it("tells a read the page went on without, by our own path's words", () => {
    reportFailedRead(`/v1/branches/${ID}/offers?q=98450`, 503);
    reportFailedRead("/v1/categories/by-slug/plumbers", 0);
    expect(lines()).toEqual([
      { kind: "api-call", call: "/v1/branches/{id}/offers", status: 503 },
      { kind: "api-call", call: "/v1/categories/by-slug/{id}", status: 0 },
    ]);
  });

  it("tells the same one once a minute, and keeps no more than 200", () => {
    vi.useFakeTimers();
    reportFailedRead("/v1/search", 503);
    reportFailedRead("/v1/search", 503);
    expect(lines()).toHaveLength(1);
    vi.advanceTimersByTime(60_000);
    reportFailedRead("/v1/search", 503);
    expect(lines()).toHaveLength(2);
    for (let status = 1; status <= 200; status++) reportFailedRead("/v1/search", status);
    reportFailedRead("/v1/search", 503); // forgotten with the rest, so it comes again
    expect(lines()).toHaveLength(203);
  });

  it("tells an answer it couldn't read", () => {
    reportUnreadable("offers");
    expect(lines()).toEqual([{ kind: "unreadable-answer", code: "offers" }]);
  });

  describe("with Grafana's address", () => {
    beforeEach(() => {
      vi.useFakeTimers();
      vi.stubEnv("OTEL_EXPORTER_OTLP_ENDPOINT", "https://otlp.test/");
    });
    afterEach(() => vi.clearAllTimers());
    const wait = () => vi.advanceTimersByTimeAsync(2_000);

    it("sends what waits, together, and nothing while a page is being drawn (review M-2)", async () => {
      vi.stubEnv("OTEL_EXPORTER_OTLP_HEADERS", "Authorization=Basic%20abc=, X-Scope=1,broken");
      register();
      reportFailedRead("/v1/search", 503);
      reportFailedRead("/v1/search", 500);
      expect(fetchMock).not.toHaveBeenCalled();
      await wait();
      expect(fetchMock).toHaveBeenCalledOnce();
      const [url, init] = fetchMock.mock.lastCall as [string, RequestInit];
      expect(url).toBe("https://otlp.test/v1/logs");
      expect(init.headers).toEqual({
        "Content-Type": "application/json",
        Authorization: "Basic abc=",
        "X-Scope": "1",
      });
      const sent = init.body as string;
      expect(sent).toContain('"itsnearby-web"');
      expect(sent.match(/Web server fault \{\\"kind\\":\\"api-call\\"/g)).toHaveLength(2);
      expect(sent).toMatch(/"timeUnixNano":"\d{19}"/);
      await wait();
      expect(fetchMock).toHaveBeenCalledOnce();
    });

    it("starts one timer however often it is asked, which doesn't hold a stop up", async () => {
      const unref = vi.fn();
      const start = vi.spyOn(globalThis, "setInterval");
      start.mockReturnValueOnce({ unref } as unknown as ReturnType<typeof setInterval>);
      register();
      register();
      expect(start).toHaveBeenCalledOnce();
      expect(unref).toHaveBeenCalledOnce();
    });

    it("starts in the middleware's runtime too, whose timers are numbers", () => {
      vi.spyOn(globalThis, "setInterval").mockReturnValueOnce(
        7 as unknown as ReturnType<typeof setInterval>,
      );
      expect(register).not.toThrow();
    });

    it("shares its lines with instrumentation.ts's own copy of the module", async () => {
      register();
      reportFailedRead("/v1/search", 503);
      vi.resetModules();
      const copy = await import("./server");
      copy.reportFailedRead("/v1/search", 503); // told already
      copy.reportFailedRead("/v1/search", 500);
      await wait();
      expect(fetchMock).toHaveBeenCalledOnce();
      const sent = fetchMock.mock.lastCall?.[1]?.body as string;
      expect(sent.match(/Web server fault/g)).toHaveLength(2);
    });

    it("keeps 200 waiting at most", async () => {
      register();
      for (let status = 1; status <= 210; status++) reportFailedRead("/v1/search", status);
      await wait();
      const sent = fetchMock.mock.lastCall?.[1]?.body as string;
      expect(sent.match(/Web server fault/g)).toHaveLength(200);
    });

    it("says so when Grafana refuses or doesn't answer, and goes on", async () => {
      register();
      const refusal = new Response("no such key", { status: 401 });
      fetchMock.mockResolvedValueOnce(refusal);
      reportFailedRead("/v1/search", 503);
      await wait();
      expect(warn).toHaveBeenCalledWith("Web server faults not sent", 401);
      expect(refusal.bodyUsed).toBe(true);
      fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch")).mockRejectedValueOnce("x");
      reportFailedRead("/v1/search", 500);
      await wait();
      expect(warn).toHaveBeenCalledWith("Web server faults not sent", "TypeError");
      reportFailedRead("/v1/search", 501);
      await wait();
      expect(warn).toHaveBeenCalledWith("Web server faults not sent", "");
    });
  });

  it("sends nothing without one", async () => {
    vi.useFakeTimers();
    register();
    reportFailedRead("/v1/search", 503);
    await vi.advanceTimersByTimeAsync(10_000);
    expect(fetchMock).not.toHaveBeenCalled();
    expect(lines()).toHaveLength(1);
    expect(warn).toHaveBeenCalledOnce(); // the line, and nothing about a send that failed
  });

  it("names the browser's and the platform's own refusals as one type", () => {
    reportServerError(new DOMException("98450", "NotAllowedError"), "/", "/elsewhere", "route");
    expect(lines()).toEqual([expect.objectContaining({ name: "DOMException" })]);
  });
});
