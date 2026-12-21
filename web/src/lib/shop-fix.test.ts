import { afterEach, describe, expect, it, vi } from "vitest";
import { isCloseEnough, MAX_SHOP_ACCURACY_M, takeShopFix } from "./shop-fix";

// ST-053 slice c1 (design §33.3, §33.10 item 5; AC-c2, D029): the storefront's own GPS fix.

type GetCurrentPosition = Geolocation["getCurrentPosition"];

function stubGeolocation(answer: Parameters<typeof vi.fn<GetCurrentPosition>>[0]) {
  const getCurrentPosition = vi.fn<GetCurrentPosition>(answer);
  Object.defineProperty(navigator, "geolocation", {
    value: { getCurrentPosition },
    configurable: true,
  });
  return getCurrentPosition;
}

function position(latitude: number, longitude: number, accuracy: number) {
  return { coords: { latitude, longitude, accuracy } } as GeolocationPosition;
}

afterEach(() => {
  Reflect.deleteProperty(navigator, "geolocation");
  localStorage.clear();
  sessionStorage.clear();
});

describe("the shop's GPS fix", () => {
  it("asks once, fresh, with high accuracy, for up to 20 s, keeping full precision", async () => {
    const getCurrentPosition = stubGeolocation((success) =>
      success(position(12.971_598_7, 77.594_562_3, 12.2)),
    );
    expect(await takeShopFix()).toEqual({
      status: "fixed",
      fix: { lat: 12.971_598_7, lon: 77.594_562_3, accuracyM: 13 },
    });
    expect(getCurrentPosition).toHaveBeenCalledOnce();
    expect(getCurrentPosition.mock.calls[0]![2]).toEqual({
      enableHighAccuracy: true,
      timeout: 20_000,
      maximumAge: 0,
    });
  });

  it("Q4: keeps the point nowhere: no storage holds it after a fix", async () => {
    stubGeolocation((success) => success(position(12.971_598_7, 77.594_562_3, 5)));
    await takeShopFix();
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
  });

  it.each([
    [100, 100, true],
    [100.4, 101, false],
    [101, 101, false],
  ])("m3: %s m is sent as %s m, which is close enough: %s", async (accuracy, sent, isClose) => {
    stubGeolocation((success) => success(position(12.97, 77.59, accuracy)));
    const outcome = await takeShopFix();
    if (outcome.status !== "fixed") throw new Error("no fix");
    expect(outcome.fix.accuracyM).toBe(sent);
    expect(isCloseEnough(outcome.fix)).toBe(isClose);
  });

  it("is blocked when the owner or the browser refuses, and failed on a timeout", async () => {
    stubGeolocation((_, failure) => failure!({ code: 1 } as GeolocationPositionError));
    expect(await takeShopFix()).toEqual({ status: "blocked" });
    stubGeolocation((_, failure) => failure!({ code: 3 } as GeolocationPositionError));
    expect(await takeShopFix()).toEqual({ status: "failed" });
  });

  it("fails without asking where the browser has no geolocation", async () => {
    expect(await takeShopFix()).toEqual({ status: "failed" });
  });

  it("refuses a fix worse than the 01 §4.4 limit", () => {
    expect(MAX_SHOP_ACCURACY_M).toBe(100);
  });
});
