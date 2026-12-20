import { afterEach, describe, expect, it, vi } from "vitest";
import { firstSignal, timeoutSignal } from "./timeout";

afterEach(() => {
  vi.useRealTimers();
});

describe("a request timeout", () => {
  it("uses AbortSignal.timeout where the browser has it", () => {
    const timeout = vi.spyOn(AbortSignal, "timeout");

    timeoutSignal(5_000);

    expect(timeout).toHaveBeenCalledWith(5_000);
  });

  it("still aborts on time where it doesn't (Safari 15)", () => {
    const timeout = AbortSignal.timeout;
    Object.defineProperty(AbortSignal, "timeout", { value: undefined, configurable: true });
    vi.useFakeTimers();
    try {
      const signal = timeoutSignal(5_000);
      vi.advanceTimersByTime(4_999);
      expect(signal.aborted).toBe(false);
      vi.advanceTimersByTime(1);
      expect(signal.aborted).toBe(true);
    } finally {
      Object.defineProperty(AbortSignal, "timeout", { value: timeout, configurable: true });
    }
  });
});

describe("the first of several signals", () => {
  it("uses AbortSignal.any where the browser has it", () => {
    const any = vi.spyOn(AbortSignal, "any");
    const caller = new AbortController();

    const signal = firstSignal([caller.signal]);
    caller.abort("newer search");

    expect(any).toHaveBeenCalledOnce();
    expect(signal.reason).toBe("newer search");
  });

  describe("where it doesn't (Safari 17.3)", () => {
    function withoutAny(test: () => void) {
      const any = AbortSignal.any;
      Object.defineProperty(AbortSignal, "any", { value: undefined, configurable: true });
      try {
        test();
      } finally {
        Object.defineProperty(AbortSignal, "any", { value: any, configurable: true });
      }
    }

    it("aborts with whichever signal aborts first, and its reason", () => {
      withoutAny(() => {
        const caller = new AbortController();
        const limit = new AbortController();

        const signal = firstSignal([caller.signal, limit.signal]);
        expect(signal.aborted).toBe(false);
        limit.abort("timed out");

        expect(signal.reason).toBe("timed out");
      });
    });

    it("takes its listeners off the other signals once one aborts (CS-41)", () => {
      withoutAny(() => {
        const page = new AbortController();
        const limit = new AbortController();
        const removed = vi.spyOn(page.signal, "removeEventListener");

        const signal = firstSignal([page.signal, limit.signal]);
        limit.abort("timed out");
        page.abort("page gone");

        expect(removed).toHaveBeenCalledWith("abort", expect.any(Function));
        expect(signal.reason).toBe("timed out");
      });
    });

    it("takes off the listeners it added when a later signal is aborted already", () => {
      withoutAny(() => {
        const page = new AbortController();
        const removed = vi.spyOn(page.signal, "removeEventListener");

        firstSignal([page.signal, AbortSignal.abort("gone")]);

        expect(removed).toHaveBeenCalledWith("abort", expect.any(Function));
      });
    });

    it("is aborted at once when a signal already is", () => {
      withoutAny(() => {
        const signal = firstSignal([AbortSignal.abort("gone"), new AbortController().signal]);

        expect(signal.reason).toBe("gone");
      });
    });
  });
});
