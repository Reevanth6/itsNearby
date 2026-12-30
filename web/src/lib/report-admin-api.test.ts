import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aReportCase, aReportSummary } from "@/components/admin/reports/fixtures";
import { ApiError } from "@/lib/auth";
import { askShop, countReports, decideReport, listReports, readReport } from "./report-admin-api";

// API-90.8 (ST-071): the console's client for the report cases.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession: vi.fn<(...args: unknown[]) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  ...auth,
}));

const json = (body: unknown) => new Response(JSON.stringify(body));
const unavailable = { status: "refused", refusal: "unavailable" };

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset().mockResolvedValue(json(aReportCase()));
  vi.spyOn(console, "warn").mockImplementation(() => undefined);
});
afterEach(() => vi.restoreAllMocks());

describe("reads", () => {
  it("lists a view, and its next page", async () => {
    const offer = { id: "offer-1", title: "Fan" };
    const page = { items: [aReportSummary(), aReportSummary({ offer })], nextCursor: "next" };
    auth.getWithSession.mockImplementation(() => Promise.resolve(json(page)));
    expect(await listReports("STAFF", null)).toEqual({ status: "done", value: page });
    await listReports("CLOSED", "a+b");
    expect(auth.getWithSession.mock.calls).toEqual([
      ["/v1/admin/reports?view=STAFF"],
      ["/v1/admin/reports?view=CLOSED&cursor=a%2Bb"],
    ]);
  });

  it("counts, and reads one", async () => {
    auth.getWithSession.mockResolvedValueOnce(json({ staff: 3, shop: 5 }));
    expect(await countReports()).toEqual({ status: "done", value: { staff: 3, shop: 5 } });
    const hidden = aReportCase({ now: null, texts: [], shopAnswer: null, shopAnsweredAt: null });
    auth.getWithSession.mockResolvedValueOnce(json(hidden));
    expect(await readReport("a/b")).toEqual({ status: "done", value: hidden });
    expect(auth.getWithSession).toHaveBeenLastCalledWith("/v1/admin/reports/a%2Fb");
  });

  it.each([
    [{ items: [{ ...aReportSummary(), why: 1 }], nextCursor: null }],
    [{ items: [{ ...aReportSummary(), localityName: 1 }], nextCursor: null }],
    [{ items: [{ ...aReportSummary(), isOverdue: "no" }], nextCursor: null }],
    [{ items: [{ ...aReportSummary(), offer: { id: 1 } }], nextCursor: null }],
    [{ items: [], nextCursor: 1 }],
    [{ items: null, nextCursor: null }],
    ["text"],
  ])("doesn't show a list it can't read: %j", async (body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await listReports("STAFF", null)).toEqual(unavailable);
  });

  it("reads the item a case is about as customers see it (BUG-055)", async () => {
    const offerNow = {
      id: "offer-1",
      title: "Ceiling fan",
      price: {
        type: "FIXED",
        amount: 2499,
        confirmedAt: "2026-12-20T05:00:00Z",
        freshness: "FRESH",
      },
    };
    auth.getWithSession.mockResolvedValue(json({ ...aReportCase(), offerNow }));

    const read = await readReport("case-1");

    expect(read).toMatchObject({
      status: "done",
      value: { offerNow: { title: "Ceiling fan", price: { amountInr: 2499 }, stock: null } },
    });
  });

  it.each([
    [{ ...aReportCase(), offerNow: { id: "offer-1", title: "Ceiling fan" } }],
    [{ ...aReportCase(), summary: null }],
    [{ ...aReportCase(), businessId: 1 }],
    [{ ...aReportCase(), now: { name: "Ravi" } }],
    [{ ...aReportCase(), now: "Ravi" }],
    [{ ...aReportCase(), shopAnswer: 1 }],
    [{ ...aReportCase(), canAskShop: null }],
    [{ ...aReportCase(), texts: [{ at: 1 }] }],
    [{ ...aReportCase(), history: [{ kind: "SHOP_ASKED" }] }],
    [null],
  ])("doesn't show a case it can't read (%#)", async (body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readReport("case-1")).toEqual(unavailable);
  });

  it("doesn't count what isn't a count", async () => {
    auth.getWithSession.mockResolvedValue(json({ staff: "3", shop: 5 }));
    expect(await countReports()).toEqual(unavailable);
  });
});

describe("actions", () => {
  it("are sent at the version read, the note without its edges", async () => {
    const read = { id: "a/b", version: 4 };
    expect(await decideReport(read, { outcome: "FIXED", note: " Rang them. " })).toEqual({
      status: "done",
      value: aReportCase(),
    });
    auth.sendWithSession.mockResolvedValue(json(aReportCase()));
    await askShop(read);
    const headers = { "If-Match": '"4"' };
    expect(auth.sendWithSession.mock.calls).toEqual([
      [
        "/v1/admin/reports/a%2Fb/decision",
        "POST",
        { outcome: "FIXED", note: "Rang them." },
        headers,
      ],
      ["/v1/admin/reports/a%2Fb/ask-shop", "POST", undefined, headers],
    ]);
  });

  it("say why they were refused", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(403, "conflict_of_interest", null));
    expect(await askShop({ id: "case-1", version: 4 })).toEqual({
      status: "refused",
      refusal: "conflict-of-interest",
    });
  });
});
