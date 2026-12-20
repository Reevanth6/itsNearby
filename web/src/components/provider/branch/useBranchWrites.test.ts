import { act, renderHook } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { useBranchWrites } from "./useBranchWrites";

// ST-053 slice c1 (architect m1; a note of the c1 security review): one write at a time, even after
// a call that throws.

// The page's guard has its own tests; here any guard will do.
vi.mock("../use-call-guard", () => ({
  useCallGuard: () => () => ({ signal: new AbortController().signal, userId: "user-1" }),
}));

describe("useBranchWrites", () => {
  it("lets the next write go after a call that threw", async () => {
    const { result } = renderHook(() => useBranchWrites());
    await act(async () => {
      await expect(
        result.current.run("name", () => Promise.reject(new Error("lost"))),
      ).rejects.toThrow("lost");
    });
    expect(result.current.sending).toBeNull();
    let outcome: unknown;
    await act(async () => {
      outcome = await result.current.run("name", () => Promise.resolve({ status: "offline" }));
    });
    expect(outcome).toEqual({ status: "offline" });
  });
});
