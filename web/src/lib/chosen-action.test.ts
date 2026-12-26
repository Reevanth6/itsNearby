import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { CHOSEN_ACTION_KEY, rememberChosenAction, takeChosenAction } from "./chosen-action";

// Security scan 2026-12-26: a profile runs `?action=` only for a tap made in this tab.
const branchId = "0193b000-0000-7000-8000-0000000000aa";
const offerId = "0193b000-0000-7000-8000-0000000000bb";
const profile = `/en/b/sharma-hardware-${branchId}`;

beforeEach(() => {
  sessionStorage.clear();
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime("2026-12-26T10:00:00Z");
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("the action tapped in this tab", () => {
  it.each(["call", "directions"] as const)("is found once for %s on its profile", (action) => {
    rememberChosenAction(`${profile}?action=${action}`);

    expect(takeChosenAction(profile, action)).toBe(true);
    expect(takeChosenAction(profile, action)).toBe(false);
    expect(sessionStorage.getItem(CHOSEN_ACTION_KEY)).toBeNull();
  });

  it("is the same profile under another name, language or letter case", () => {
    rememberChosenAction(`${profile}?action=call`);

    expect(takeChosenAction(`/kn/b/Sharma-Tools-${branchId.toUpperCase()}`, "call")).toBe(true);
  });

  it("is not found for another action, another profile or an offer of the profile", () => {
    const other = profile.replace(branchId, "0193b000-0000-7000-8000-0000000000ff");
    const asked: [string, "call" | "directions"][] = [
      [profile, "directions"],
      [other, "call"],
      [`${profile}/o/drill-${offerId}`, "call"],
    ];

    for (const [pathname, action] of asked) {
      rememberChosenAction(`${profile}?action=call`);
      expect(takeChosenAction(pathname, action)).toBe(false);
      // Used up even so: a mark is one tap's.
      expect(sessionStorage.getItem(CHOSEN_ACTION_KEY)).toBeNull();
    }
  });

  it("lasts 30 minutes, the time a sign-in may take", () => {
    rememberChosenAction(`${profile}?action=call`);
    vi.advanceTimersByTime(30 * 60_000 - 1);
    expect(takeChosenAction(profile, "call")).toBe(true);

    rememberChosenAction(`${profile}?action=call`);
    vi.advanceTimersByTime(30 * 60_000);
    expect(takeChosenAction(profile, "call")).toBe(false);
  });

  it("leaves no mark for a link that asks for no action, or for one it doesn't know", () => {
    rememberChosenAction(profile);
    rememberChosenAction(`${profile}?action=whatsapp`);

    expect(sessionStorage.getItem(CHOSEN_ACTION_KEY)).toBeNull();
    expect(takeChosenAction(profile, "call")).toBe(false);
  });

  it.each(["not json", "{}", '{"action":"call","ids":"x"}', `{"action":"call","at":"now"}`])(
    "is not found in a mark that isn't one: %s",
    (stored) => {
      sessionStorage.setItem(CHOSEN_ACTION_KEY, stored);

      expect(takeChosenAction(profile, "call")).toBe(false);
    },
  );

  it("is not found in a mark dated after now", () => {
    rememberChosenAction(`${profile}?action=call`);
    vi.setSystemTime("2026-12-26T09:00:00Z");

    expect(takeChosenAction(profile, "call")).toBe(false);
  });

  it("runs nothing, and breaks nothing, where the browser refuses storage", () => {
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new DOMException("refused", "SecurityError");
    });
    rememberChosenAction(`${profile}?action=call`);
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new DOMException("refused", "SecurityError");
    });

    expect(takeChosenAction(profile, "call")).toBe(false);
  });
});
