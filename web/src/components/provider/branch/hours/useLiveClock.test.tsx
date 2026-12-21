import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aSchedule, aStatus, HOUR_MS, NOW } from "./status-test-kit";
import { useLiveClock } from "./useLiveClock";

// ST-053 slice d, the live-status page's clock (design §36.8 item 8; UX M7; architect D-A8).

beforeEach(() => {
  vi.useFakeTimers({
    toFake: ["Date", "setTimeout", "clearTimeout", "setInterval", "clearInterval"],
  });
  vi.setSystemTime(NOW);
});

afterEach(() => {
  vi.useRealTimers();
});

describe("the live clock", () => {
  it("times nothing without a status, and a read one by its expiresAt", () => {
    const none = renderHook(() => useLiveClock(aSchedule(), () => {}));
    expect(none.result.current.expiry).toBeUndefined();
    const status = aStatus("BUSY", 0, 2);
    const read = renderHook(() => useLiveClock(aSchedule({ liveStatus: status }), () => {}));
    expect(read.result.current.expiry).toBe(Date.parse(status.expiresAt));
  });

  it("D-A8: times its own set from the answer's arrival, until another tag is read", () => {
    const status = aStatus("BUSY", 5 * HOUR_MS, 1);
    const { result, rerender } = renderHook(
      ({ tag }) => useLiveClock(aSchedule({ liveStatus: status, liveStatusTag: tag }), () => {}),
      { initialProps: { tag: "tag-2" } },
    );
    act(() => result.current.answered("tag-2", HOUR_MS));
    expect(result.current.expiry).toBe(NOW + HOUR_MS);
    rerender({ tag: "tag-3" });
    expect(result.current.expiry).toBe(Date.parse(status.expiresAt));
  });

  it("M7: ticks at the status's end, and every minute", () => {
    // It runs out 30 s after a minute tick, so the end is the timer's, not the tick's.
    const status = aStatus("BUSY", 30_000, 1);
    const endsAt = NOW + HOUR_MS - 30_000;
    const { result } = renderHook(() => useLiveClock(aSchedule({ liveStatus: status }), () => {}));
    act(() => void vi.advanceTimersByTime(59_999));
    expect(result.current.now).toBe(NOW);
    act(() => void vi.advanceTimersByTime(1));
    expect(result.current.now).toBe(NOW + 60_000);
    act(() => void vi.advanceTimersByTime(endsAt - NOW - 60_000));
    expect(result.current.now).toBe(endsAt);
  });

  it("calls the latest reload on focus, and stops listening once gone", () => {
    const first = vi.fn();
    const second = vi.fn();
    const { rerender, unmount, result } = renderHook(
      ({ reload }) => useLiveClock(aSchedule(), reload),
      { initialProps: { reload: first } },
    );
    rerender({ reload: second });
    act(() => void window.dispatchEvent(new Event("focus")));
    expect(first).not.toHaveBeenCalled();
    expect(second).toHaveBeenCalledTimes(1);
    act(() => void window.dispatchEvent(new Event("offline")));
    expect(result.current.isOnline).toBe(false);
    unmount();
    window.dispatchEvent(new Event("focus"));
    window.dispatchEvent(new Event("online"));
    expect(second).toHaveBeenCalledTimes(1);
    expect(vi.getTimerCount()).toBe(0);
  });
});
