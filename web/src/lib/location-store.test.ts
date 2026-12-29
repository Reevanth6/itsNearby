import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  freshLocationModule,
  gym,
  home,
  kept,
  koramangala,
  nothingStored,
  store,
  STORAGE_KEY,
  VISIT_KEY,
} from "@/test/stored-location";

// The store over localStorage and sessionStorage (LOC-01.8, LOC-02 for guests), with other tabs.

let location: Awaited<ReturnType<typeof freshLocationModule>>;

beforeEach(async () => {
  location = await freshLocationModule();
});

describe("what this device remembers", () => {
  it("is nothing at first", () => {
    expect(location.getStoredLocation()).toEqual(nothingStored);
  });

  it("keeps a choice with the schema version, and marks it as made in this visit", () => {
    location.chooseOrigin(koramangala);

    expect(kept()).toEqual({ version: 1, lastUsed: koramangala, savedPlaces: [] });
    expect(sessionStorage.getItem(VISIT_KEY)).toBe(koramangala.chosenAt);
    expect(location.getStoredLocation()).toEqual({
      lastUsed: koramangala,
      isChosenThisVisit: true,
      savedPlaces: [],
    });
  });

  it("reads a choice from an earlier visit as last used", () => {
    store({ version: 1, lastUsed: koramangala, savedPlaces: [home] });

    expect(location.getStoredLocation()).toEqual({
      lastUsed: koramangala,
      isChosenThisVisit: false,
      savedPlaces: [home],
    });
  });

  it("reads a choice made earlier in this visit as chosen in this visit, after a reload", () => {
    store({ version: 1, lastUsed: koramangala, savedPlaces: [] });
    sessionStorage.setItem(VISIT_KEY, koramangala.chosenAt);

    expect(location.getStoredLocation().isChosenThisVisit).toBe(true);
  });

  it("returns the same object until something changes (useSyncExternalStore)", () => {
    expect(location.getStoredLocation()).toBe(location.getStoredLocation());
  });

  it("saves places, Home replacing Home, and removes them", () => {
    const newHome = { ...home, id: "place-home-2", localityName: "Indiranagar" };

    location.savePlace(home);
    location.savePlace(gym);
    location.savePlace(newHome);
    expect(location.getStoredLocation().savedPlaces).toEqual([gym, newHome]);

    location.removePlace(gym.id);
    expect(kept()).toEqual({ version: 1, lastUsed: null, savedPlaces: [newHome] });
  });

  it("keeps the saved places when a new origin is chosen (AC-LOC-02)", () => {
    location.savePlace(home);

    location.chooseOrigin(koramangala);

    expect(location.getStoredLocation().savedPlaces).toEqual([home]);
  });

  it("still works for this visit when storage is blocked", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new DOMException("blocked", "SecurityError");
    });
    const setItem = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new DOMException("full", "QuotaExceededError");
    });
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});

    expect(location.getStoredLocation()).toEqual(nothingStored);
    location.chooseOrigin(koramangala);

    expect(location.getStoredLocation().lastUsed).toEqual(koramangala);
    expect(setItem).toHaveBeenCalled();
    expect(warn).toHaveBeenCalledWith(
      "Location could not be kept on this device",
      expect.anything(),
    );
  });
});

describe("in React (useStoredLocation)", () => {
  it("follows this tab's choices", () => {
    const { result } = renderHook(() => location.useStoredLocation());
    expect(result.current).toEqual(nothingStored);

    act(() => location.chooseOrigin(koramangala));

    expect(result.current?.lastUsed).toEqual(koramangala);
  });

  it("follows another tab's choices and a cleared storage, and nothing else", () => {
    const { result } = renderHook(() => location.useStoredLocation());

    store({ version: 1, lastUsed: koramangala, savedPlaces: [] });
    act(() => {
      window.dispatchEvent(new StorageEvent("storage", { key: "itsnearby.deviceId" }));
    });
    expect(result.current?.lastUsed).toBeNull();

    act(() => {
      window.dispatchEvent(new StorageEvent("storage", { key: STORAGE_KEY }));
    });
    expect(result.current).toEqual({
      lastUsed: koramangala,
      isChosenThisVisit: false,
      savedPlaces: [],
    });

    localStorage.clear();
    act(() => {
      window.dispatchEvent(new StorageEvent("storage", { key: null }));
    });
    expect(result.current).toEqual(nothingStored);
  });

  it("stops listening to other tabs when nothing shows the location", () => {
    const removeListener = vi.spyOn(window, "removeEventListener");
    const first = renderHook(() => location.useStoredLocation());
    const second = renderHook(() => location.useStoredLocation());

    first.unmount();
    expect(removeListener).not.toHaveBeenCalledWith("storage", expect.anything());

    second.unmount();
    expect(removeListener).toHaveBeenCalledWith("storage", expect.any(Function));
  });
});

describe("another tab's changes are never lost (CS-47, AC-LOC-02)", () => {
  it("keeps a place another tab saved while nothing here was listening", () => {
    const chip = renderHook(() => location.useStoredLocation());
    chip.unmount();
    // Another tab saves a place; this page, on a page with no chip, hears nothing.
    store({ version: 1, lastUsed: null, savedPlaces: [gym] });

    const again = renderHook(() => location.useStoredLocation());
    expect(again.result.current?.savedPlaces).toEqual([gym]);
    act(() => location.chooseOrigin(koramangala));

    expect(kept()).toEqual({ version: 1, lastUsed: koramangala, savedPlaces: [gym] });
  });

  it("refuses a place against what storage holds, writing nothing (LOC-02.1)", () => {
    expect(location.getStoredLocation().savedPlaces).toEqual([]);
    store({ version: 1, lastUsed: null, savedPlaces: [gym] });

    expect(location.savePlace({ ...gym, id: "place-gym-2", customName: "GYM" })).toBe("nameTaken");
    expect(kept()).toEqual({ version: 1, lastUsed: null, savedPlaces: [gym] });
  });

  it("starts each change from what storage holds, not from this page's copy", () => {
    expect(location.getStoredLocation().savedPlaces).toEqual([]);
    store({ version: 1, lastUsed: null, savedPlaces: [gym] });

    location.savePlace(home);

    expect(kept()).toEqual({ version: 1, lastUsed: null, savedPlaces: [gym, home] });
  });

  it("doesn't bring back a place another tab removed", () => {
    store({ version: 1, lastUsed: null, savedPlaces: [home, gym] });
    expect(location.getStoredLocation().savedPlaces).toEqual([home, gym]);
    store({ version: 1, lastUsed: null, savedPlaces: [home] });

    location.removePlace("not-saved");

    expect(location.getStoredLocation().savedPlaces).toEqual([home]);
  });

  it("keeps this page's choice when the write failed and storage is unchanged", () => {
    vi.spyOn(console, "warn").mockImplementation(() => {});
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new DOMException("full", "QuotaExceededError");
    });

    location.chooseOrigin(koramangala);
    renderHook(() => location.useStoredLocation());

    expect(location.getStoredLocation().lastUsed).toEqual(koramangala);
  });

  it("notifies only when storage really changed", () => {
    const listener = vi.fn();
    const unsubscribe = location.subscribeToLocation(listener);

    window.dispatchEvent(new StorageEvent("storage", { key: STORAGE_KEY }));
    expect(listener).not.toHaveBeenCalled();

    sessionStorage.setItem(VISIT_KEY, "2026-12-07T09:00:00.000Z");
    window.dispatchEvent(new StorageEvent("storage", { key: STORAGE_KEY }));
    expect(listener).toHaveBeenCalledOnce();
    unsubscribe();
  });

  it("reads nothing afresh while storage is blocked, keeping this visit's choice", () => {
    location.chooseOrigin(koramangala);
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new DOMException("blocked", "SecurityError");
    });

    const { result } = renderHook(() => location.useStoredLocation());

    expect(result.current?.lastUsed).toEqual(koramangala);
  });
});

describe("the area at a sign-out (LOC-01.8)", () => {
  it("goes, also as this visit's choice, and the saved places stay", () => {
    store({ version: 1, lastUsed: koramangala, savedPlaces: [home, gym] });
    location.chooseOrigin(koramangala);

    location.forgetArea();

    const placesOnly = { ...nothingStored, savedPlaces: [home, gym] };
    expect(location.getStoredLocation()).toEqual(placesOnly);
    expect(kept()).toEqual({ version: 1, lastUsed: null, savedPlaces: [home, gym] });
  });

  it("keeps a place that another tab saved a moment ago", () => {
    location.chooseOrigin(koramangala);
    store({ version: 1, lastUsed: koramangala, savedPlaces: [home] });

    location.forgetArea();

    expect(kept()).toEqual({ version: 1, lastUsed: null, savedPlaces: [home] });
  });
});
