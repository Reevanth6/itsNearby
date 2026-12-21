import { act, renderHook, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { BranchOutcome } from "@/lib/branches-api";
import { useKeyedRead } from "./useKeyedRead";

// ST-053 slice d (design §36.1; security S-56; architect m6): a read for this person and branch,
// whose late answer for another is dropped.

let userId: string | null = "user-1";
vi.mock("../../ProviderLocale", () => ({
  useProviderLocale: () => ({ session: { user: userId === null ? null : { id: userId } } }),
}));

type Pending = {
  branchId: string;
  guard: CallGuard;
  answer: (outcome: BranchOutcome<string>) => void;
};
let pending: Pending[] = [];
const reader = (branchId: string, guard: CallGuard) =>
  new Promise<BranchOutcome<string>>((resolve) =>
    pending.push({ branchId, guard, answer: resolve }),
  );
const found = (value: string): BranchOutcome<string> => ({ status: "found", value });

beforeEach(() => {
  userId = "user-1";
  pending = [];
});

const answer = async (index: number, outcome: BranchOutcome<string>) => {
  await act(async () => {
    pending[index]!.answer(outcome);
    await Promise.resolve();
  });
};

describe("useKeyedRead (S-56)", () => {
  it("reads the branch for this person, and holds null until the answer", async () => {
    const { result } = renderHook(() => useKeyedRead("b1", reader));
    expect(result.current.read).toBeNull();
    expect(pending[0]?.branchId).toBe("b1");
    expect(pending[0]?.guard.userId).toBe("user-1");
    await answer(0, found("first"));
    expect(result.current.read).toEqual(found("first"));
  });

  it("aborts the read for a branch left, and drops its late answer (m6)", async () => {
    const { result, rerender } = renderHook(({ id }) => useKeyedRead(id, reader), {
      initialProps: { id: "b1" },
    });
    rerender({ id: "b2" });
    expect(pending[0]?.guard.signal.aborted).toBe(true);
    await answer(0, found("for b1"));
    expect(result.current.read).toBeNull();
    await answer(1, found("for b2"));
    expect(result.current.read).toEqual(found("for b2"));
  });

  it("shows nothing read for the last person once another is signed in", async () => {
    const { result, rerender } = renderHook(() => useKeyedRead("b1", reader));
    await answer(0, found("user-1's"));
    userId = "user-2";
    rerender();
    expect(result.current.read).toBeNull();
    expect(pending[1]?.guard.userId).toBe("user-2");
  });

  it("reads nothing while signed out", () => {
    userId = null;
    const { result } = renderHook(() => useKeyedRead("b1", reader));
    expect(pending).toHaveLength(0);
    expect(result.current.read).toBeNull();
  });

  it("keeps the page through a reload until the new answer", async () => {
    const { result } = renderHook(() => useKeyedRead("b1", reader));
    await answer(0, found("old"));
    act(() => result.current.reload());
    expect(result.current.reloads).toBe(1);
    expect(pending).toHaveLength(2);
    expect(result.current.read).toEqual(found("old"));
    await answer(1, found("new"));
    expect(result.current.read).toEqual(found("new"));
  });

  it("drops a reloaded read's late answer, which came after the newer one", async () => {
    const { result } = renderHook(() => useKeyedRead("b1", reader));
    act(() => result.current.reload());
    expect(pending[0]?.guard.signal.aborted).toBe(true);
    await answer(1, found("new"));
    await answer(0, found("old"));
    expect(result.current.read).toEqual(found("new"));
  });

  it("takes a replacement as the read", async () => {
    const { result } = renderHook(() => useKeyedRead("b1", reader));
    act(() => result.current.replace("saved"));
    await waitFor(() => expect(result.current.read).toEqual(found("saved")));
  });

  it("aborts its read when the page goes", () => {
    const { unmount } = renderHook(() => useKeyedRead("b1", reader));
    unmount();
    expect(pending[0]?.guard.signal.aborted).toBe(true);
  });
});
