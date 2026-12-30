import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// BUG-070: a page left while it renews the session. The next page finds its note, and must not use
// the refresh cookie before the API's answer to the first has brought the new one.

type LeftRenewal = typeof import("./left-renewal");

const NOTE = "itsnearby.renewalBegan";
const NOW = new Date("2026-12-30T10:00:00Z");

let page: LeftRenewal;

/** A page load: the module as new, the browser's storage as it was. */
async function loadPage(): Promise<void> {
  vi.resetModules();
  page = await import("./left-renewal");
}

/** How long the wait lasts, in ms: looked at every 100. */
async function waited(): Promise<number> {
  let isOver = false;
  void page.untilLeftRenewalIsAnswered().then(() => (isOver = true));
  await vi.advanceTimersByTimeAsync(0);
  let ms = 0;
  for (; !isOver && ms < 60_000; ms += 100) await vi.advanceTimersByTimeAsync(100);
  return ms;
}

const never = () => new Promise<never>(() => {});

beforeEach(async () => {
  localStorage.clear();
  vi.useFakeTimers({ now: NOW });
  await loadPage();
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("a renewal the page was left with", () => {
  it("is waited for by the next page, until three seconds after it began", async () => {
    void page.noting(never);
    await vi.advanceTimersByTimeAsync(400);
    await loadPage();

    expect(await waited()).toBe(2_600);
  });

  it("isn't waited for once it was answered", async () => {
    expect(await page.noting(async () => "the new token")).toBe("the new token");
    await loadPage();

    expect(localStorage.getItem(NOTE)).toBeNull();
    expect(await waited()).toBe(0);
  });

  it("is still waited for when another tab's earlier one is answered", async () => {
    let answerTheFirst = (_: string) => {};
    const first = page.noting(() => new Promise<string>((resolve) => (answerTheFirst = resolve)));
    await vi.advanceTimersByTimeAsync(400);
    await loadPage(); // the other tab, which is left in the middle of its own
    void page.noting(never);

    answerTheFirst("the new token");
    await first;
    await loadPage();

    expect(await waited()).toBe(3_000);
  });

  it("is waited for after it failed, as the API may have taken the cookie", async () => {
    await expect(page.noting(() => Promise.reject(new Error("offline")))).rejects.toThrow();
    await loadPage();

    expect(await waited()).toBe(3_000);
  });

  it("isn't waited for by the page that made it, which knows how it ended", async () => {
    await expect(page.noting(() => Promise.reject(new Error("offline")))).rejects.toThrow();

    expect(await waited()).toBe(0);
  });

  it.each([
    ["is three seconds old", NOW.getTime() - 3_000],
    ["is of a clock that was set back since", NOW.getTime() + 1],
    ["is no time at all", "yesterday"],
  ])("isn't waited for when its note %s", async (_what, began) => {
    localStorage.setItem(NOTE, String(began));

    expect(await waited()).toBe(0);
  });

  it("can't be noted where storage is blocked: the renewal still runs", async () => {
    const blocked = () => {
      throw new DOMException("denied", "SecurityError");
    };
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(blocked);
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(blocked);
    vi.spyOn(Storage.prototype, "removeItem").mockImplementation(blocked);

    expect(await page.noting(async () => "the new token")).toBe("the new token");
    expect(await waited()).toBe(0);
  });
});
