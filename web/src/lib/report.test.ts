import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  canShopAnswer,
  isStaffOnly,
  OFFER_REASONS,
  REPORT_DEVICE_KEY,
  sendReport,
  shopReasonsOf,
} from "./report";

// ST-071 (design §1, §3; DEC-093): what can be said to be wrong, and a report that leads to nobody.

const report = { branchId: "branch-1", reason: "WRONG_PHONE", details: "98450 12345" } as const;
const fetched = vi.fn<typeof fetch>();
const answer = (status: number, body: unknown = {}) =>
  new Response(JSON.stringify(body), { status });
const sentTo = (call = 0) => fetched.mock.calls[call]![0];
const sent = (call = 0) => fetched.mock.calls[call]![1]!;
const deviceOf = (call = 0) => (sent(call).headers as Record<string, string>)["X-Device-Id"];

beforeEach(() => {
  localStorage.clear();
  fetched.mockReset().mockResolvedValue(answer(202, { isShopAsked: true }));
  vi.stubGlobal("fetch", fetched);
});

describe("the reasons", () => {
  it("are about where a shop is, or where it goes, by its kind", () => {
    const reasonsOf = (locationType: "STOREFRONT" | "SERVICE_AREA_ONLY" | "HYBRID") =>
      shopReasonsOf({ locationType, operationalStatus: "ACTIVE" });

    expect(reasonsOf("STOREFRONT")).toEqual([
      "WRONG_PHONE",
      "WRONG_LOCATION",
      "WRONG_HOURS",
      "PERMANENTLY_CLOSED",
      "SUSPICIOUS_BEHAVIOR",
      "OTHER",
    ]);
    // It shows no address, so none can be wrong (LOC-05).
    expect(reasonsOf("SERVICE_AREA_ONLY")).not.toContain("WRONG_LOCATION");
    expect(reasonsOf("SERVICE_AREA_ONLY")).toContain("WRONG_COVERAGE");
    expect(reasonsOf("HYBRID").slice(1, 3)).toEqual(["WRONG_LOCATION", "WRONG_COVERAGE"]);
  });

  it("don't say that a closed shop has closed", () => {
    const closed = { locationType: "STOREFRONT", operationalStatus: "PERMANENTLY_CLOSED" } as const;
    expect(shopReasonsOf(closed)).not.toContain("PERMANENTLY_CLOSED");
  });

  it("that only staff read are a fraud and something else", () => {
    expect(OFFER_REASONS.filter(isStaffOnly)).toEqual(["SUSPICIOUS_BEHAVIOR", "OTHER"]);
  });

  it("reach a shop that is managed and not closed for good", () => {
    const shop = { managementStatus: "MANAGED", operationalStatus: "TEMPORARILY_CLOSED" } as const;
    expect(canShopAnswer(shop)).toBe(true);
    expect(canShopAnswer({ ...shop, managementStatus: "UNMANAGED" })).toBe(false);
    expect(canShopAnswer({ ...shop, managementStatus: "NEVER_MANAGED" })).toBe(false);
    expect(canShopAnswer({ ...shop, operationalStatus: "PERMANENTLY_CLOSED" })).toBe(false);
  });
});

describe("sending a report", () => {
  it("takes no cookie, no token and no id that signing in uses", async () => {
    localStorage.setItem("itsnearby.deviceId", "the-sign-in-device");

    expect(await sendReport(report)).toEqual({ status: "taken", isShopAsked: true });

    expect(sentTo()).toMatch(/\/v1\/reports$/);
    expect(sent().credentials).toBe("omit");
    expect(Object.keys(sent().headers!)).toEqual(["Content-Type", "X-Device-Id"]);
    expect(deviceOf()).not.toBe("the-sign-in-device");
    expect(localStorage.getItem(REPORT_DEVICE_KEY)).toBe(deviceOf());
    expect(JSON.parse(sent().body as string)).toEqual(report);
  });

  it("is one device's each time, also without storage", async () => {
    await sendReport(report);
    await sendReport(report);
    expect(deviceOf(1)).toBe(deviceOf(0));

    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    await sendReport(report);
    await sendReport(report);
    expect(deviceOf(2)).toMatch(/^[0-9a-f-]{36}$/);
    expect(deviceOf(3)).toBe(deviceOf(2));
  });

  it.each([
    [404, "gone"],
    [429, "limited"],
    [400, "failed"],
    [500, "failed"],
  ])("a %i is %s", async (status, means) => {
    fetched.mockResolvedValue(answer(status));
    expect(await sendReport(report)).toEqual({ status: means });
  });

  it("is offline without an answer", async () => {
    fetched.mockRejectedValue(new TypeError("no network"));
    expect(await sendReport(report)).toEqual({ status: "offline" });
  });

  it.each([[{ isShopAsked: false }], [{}], [null]])(
    "doesn't say that the shop is asked when the answer doesn't: %j",
    async (body) => {
      fetched.mockResolvedValue(answer(202, body));
      expect(await sendReport(report)).toEqual({ status: "taken", isShopAsked: false });
    },
  );

  it("is taken though its answer can't be read", async () => {
    fetched.mockResolvedValue(new Response("<html>", { status: 202 }));
    expect(await sendReport(report)).toEqual({ status: "taken", isShopAsked: false });
  });
});
