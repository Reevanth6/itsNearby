import { afterEach, describe, expect, it, vi } from "vitest";
import { currentFix, FixError } from "./geolocation";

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

function positionError(code: number) {
  return { code } as GeolocationPositionError;
}

afterEach(() => {
  Reflect.deleteProperty(navigator, "geolocation");
});

describe("one foreground fix (LOC-01.1, D029)", () => {
  it("asks once, fresh, without high accuracy, for up to 10 s (SCR-MC-02)", async () => {
    const getCurrentPosition = stubGeolocation((success) =>
      success(position(12.9716, 77.5946, 30)),
    );

    await currentFix();

    expect(getCurrentPosition).toHaveBeenCalledOnce();
    expect(getCurrentPosition.mock.calls[0]![2]).toEqual({
      enableHighAccuracy: false,
      timeout: 10_000,
      maximumAge: 0,
    });
  });

  it("rounds the fix to 3 decimal places before anything uses it (LOC-01.4)", async () => {
    stubGeolocation((success) => success(position(12.971_649, 77.594_51, 30)));

    expect(await currentFix()).toEqual({
      point: { lat: 12.972, lon: 77.595 },
      isApproximate: false,
    });
  });

  it.each([
    [1_000, false],
    [1_001, true],
  ])(
    "calls a fix accurate to %i m approximate: %s (worse than 1 km)",
    async (accuracy, expected) => {
      stubGeolocation((success) => success(position(12.97, 77.59, accuracy)));

      expect((await currentFix()).isApproximate).toBe(expected);
    },
  );

  it.each([
    [1, "denied"],
    [2, "failed"],
    [3, "failed"],
  ])("turns position error %i into %s", async (code, reason) => {
    stubGeolocation((_, failure) => failure!(positionError(code)));

    const error = await currentFix().catch((caught: unknown) => caught);

    expect(error).toBeInstanceOf(FixError);
    expect(error).toMatchObject({ name: "FixError", reason, message: reason });
  });

  it("fails without asking where the browser has no geolocation", async () => {
    await expect(currentFix()).rejects.toMatchObject({ reason: "failed" });
  });
});
