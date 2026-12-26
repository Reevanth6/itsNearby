import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aShopReport } from "@/components/provider/today/shop-report-fixtures";
import { ApiError, type CallGuard } from "@/lib/auth";
import { answerShopReport, readShopReports } from "./shop-reports-api";

// API-70.9, API-70.10 (ST-071): the owner's client for what customers say is wrong.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown) => Promise<Response>>(),
  sendWithSession: vi.fn<(...args: unknown[]) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  ...auth,
}));

const guard: CallGuard = { signal: new AbortController().signal, userId: "user-1" };
const listed = (...items: unknown[]) =>
  auth.getWithSession.mockResolvedValue(new Response(JSON.stringify({ items })));

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset().mockResolvedValue(new Response(null, { status: 204 }));
  vi.spyOn(console, "warn").mockImplementation(() => undefined);
});
afterEach(() => vi.restoreAllMocks());

describe("reading", () => {
  it("asks for one business's, as the person the page is for", async () => {
    const offer = { id: "offer-1", title: "Ceiling fan" };
    const reports = [aShopReport(), aShopReport({ id: "report-2", offer, reason: "WRONG_PRICE" })];
    listed(...reports);
    expect(await readShopReports("a&b", guard)).toEqual({ status: "found", value: reports });
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/provider/reports?businessId=a%26b",
      guard,
    );
  });

  it("leaves out one it has no words for, or can't read", async () => {
    listed(
      aShopReport(),
      { ...aShopReport(), reason: "SUSPICIOUS_BEHAVIOR" },
      { ...aShopReport(), people: "2" },
      { ...aShopReport(), answerBy: null },
      { ...aShopReport(), currentPhone: 9 },
      { ...aShopReport(), offer: { id: "offer-1" } },
      { ...aShopReport(), offer: "fan" },
      "report",
    );
    expect(await readShopReports("b", guard)).toEqual({ status: "found", value: [aShopReport()] });
  });

  it.each([[{}], [{ items: "none" }], ["text"]])(
    "is unavailable when the answer has another shape: %j",
    async (body) => {
      auth.getWithSession.mockResolvedValue(new Response(JSON.stringify(body)));
      expect(await readShopReports("b", guard)).toEqual({ status: "unavailable" });
    },
  );
});

describe("answering", () => {
  it("sends the answer at the version read", async () => {
    const report = aShopReport({ id: "a/b" });
    expect(await answerShopReport(report, "FIXED", guard)).toEqual({
      status: "found",
      value: null,
    });
    expect(auth.sendWithSession).toHaveBeenCalledExactlyOnceWith(
      "/v1/provider/reports/a%2Fb/response",
      "POST",
      { answer: "FIXED" },
      { "If-Match": '"3"' },
      guard,
    );
  });

  it("says why it wasn't taken", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "version_conflict", null));
    expect(await answerShopReport(aShopReport(), "RIGHT", guard)).toEqual({ status: "conflict" });
  });
});
