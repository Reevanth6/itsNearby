import { afterEach, describe, expect, it, vi } from "vitest";
import { oneTabAtATime } from "./one-tab";

// DEC-009, DEC-097: two uses of the refresh cookie never overlap.

const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

afterEach(() => {
  Reflect.deleteProperty(navigator, "locks");
});

describe("one use of the refresh cookie at a time", () => {
  it("asks the browser's lock, which every tab shares", async () => {
    const request = vi.fn((_name: string, work: () => Promise<unknown>) => work());
    Object.defineProperty(navigator, "locks", { value: { request }, configurable: true });

    expect(await oneTabAtATime(async () => "done")).toBe("done");

    expect(request).toHaveBeenCalledExactlyOnceWith("itsnearby-refresh", expect.any(Function));
  });

  it("where the browser refuses its lock, takes turns in this tab", async () => {
    const request = () => Promise.reject(new DOMException("denied", "SecurityError"));
    Object.defineProperty(navigator, "locks", { value: { request }, configurable: true });
    const work = vi.fn(async () => "done");

    expect(await oneTabAtATime(work)).toBe("done");

    expect(work).toHaveBeenCalledOnce();
  });

  it("passes on the work's own failure, without doing it again", async () => {
    const request = (_name: string, work: () => Promise<unknown>) => work();
    Object.defineProperty(navigator, "locks", { value: { request }, configurable: true });
    const work = vi.fn(() => Promise.reject(new Error("offline")));

    await expect(oneTabAtATime(work)).rejects.toThrow("offline");

    expect(work).toHaveBeenCalledOnce();
  });

  it("without the browser's lock, takes turns in this tab, also after one failed", async () => {
    const order: string[] = [];
    let fail!: (reason: Error) => void;
    const first = oneTabAtATime(async () => {
      order.push("first begins");
      await new Promise((_resolve, reject) => (fail = reject));
    });
    const second = oneTabAtATime(async () => {
      order.push("second begins");
      return 2;
    });
    await settle();
    expect(order).toEqual(["first begins"]);

    fail(new Error("offline"));

    await expect(first).rejects.toThrow("offline");
    expect(await second).toBe(2);
    expect(order).toEqual(["first begins", "second begins"]);
  });
});
