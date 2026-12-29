import { act, renderHook } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Claim, ClaimsOutcome } from "@/lib/claims-api";
import { aClaim } from "../claim-fixtures";
import { useAttemptKey, useClaimAction } from "./useClaimAction";

const guard = vi.hoisted(() => ({ signal: new AbortController().signal, userId: "user-1" }));
vi.mock("../use-call-guard", () => ({ useCallGuard: () => () => guard }));

// ST-053 slice f (design §27.3, §28.2 S-38): one claim action at a time, its refusal kept, a late
// answer dropped; one Idempotency-Key per attempt.

function pending() {
  let settle: (outcome: ClaimsOutcome<Claim>) => void = () => {};
  const promise = new Promise<ClaimsOutcome<Claim>>((resolve) => (settle = resolve));
  return { promise, settle };
}

describe("useClaimAction", () => {
  it("sends one action at a time, even two calls before the next render", async () => {
    const onActed = vi.fn();
    const { result } = renderHook(() => useClaimAction(onActed));
    const answer = pending();
    const call = vi.fn(() => answer.promise);
    await act(async () => {
      void result.current.run(call);
      void result.current.run(call);
    });
    expect(call).toHaveBeenCalledOnce();
    // S-48: the call is given the guard naming the person it is for.
    expect(call).toHaveBeenCalledWith(guard);
    expect(result.current.isSending).toBe(true);
    await act(async () => answer.settle({ status: "found", value: aClaim() }));
    expect(onActed).toHaveBeenCalledWith(aClaim());
    expect(result.current.isSending).toBe(false);
    await act(async () => result.current.run(call));
    expect(call).toHaveBeenCalledTimes(2);
  });

  it("keeps a refusal for the form, and clears it on the next try", async () => {
    const onActed = vi.fn();
    const onRefused = vi.fn();
    const { result } = renderHook(() => useClaimAction(onActed, onRefused));
    await act(async () => result.current.run(() => Promise.resolve({ status: "offline" })));
    expect(result.current.refusal).toEqual({ status: "offline" });
    expect(onRefused).toHaveBeenCalledExactlyOnceWith({ status: "offline" });
    const answer = pending();
    await act(async () => void result.current.run(() => answer.promise));
    expect(result.current.refusal).toBeNull();
    expect(onActed).not.toHaveBeenCalled();
  });

  it("S-38: drops an answer that comes back after the view went", async () => {
    const onActed = vi.fn();
    const { result, unmount } = renderHook(() => useClaimAction(onActed));
    const answer = pending();
    await act(async () => void result.current.run(() => answer.promise));
    unmount();
    await act(async () => answer.settle({ status: "found", value: aClaim() }));
    expect(onActed).not.toHaveBeenCalled();
  });
});

describe("useAttemptKey", () => {
  it("§27.3: keeps the key for the same content and makes a new one when it changes", () => {
    const { result, rerender } = renderHook(({ content }) => useAttemptKey(content), {
      initialProps: { content: "a" },
    });
    const first = result.current;
    rerender({ content: "a" });
    expect(result.current).toBe(first);
    rerender({ content: "b" });
    const second = result.current;
    expect(second).not.toBe(first);
    rerender({ content: "b" });
    expect(result.current).toBe(second);
  });
});
