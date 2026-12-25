import { act, renderHook } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import { useMayActAsPlatformAdmin, useStaffRead } from "./useStaffRead";

// ST-081 slice 3: a read belongs to the person who asked for it (CS-40, S-11).

const auth = vi.hoisted(() => ({
  session: { status: "signed-in", user: { id: "staff-1" } } as {
    status: string;
    user: { id: string } | null;
  },
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const api = vi.hoisted(() => ({ mayActAsPlatformAdmin: vi.fn<() => Promise<boolean>>() }));
vi.mock("@/lib/enforcement-api", () => api);

const later = <T,>() => {
  let settle!: (value: T) => void;
  const promise = new Promise<T>((resolve) => (settle = resolve));
  return { promise, settle };
};

beforeEach(() => {
  auth.session = { status: "signed-in", user: { id: "staff-1" } };
});

it("forgets the last person's answers, also ones that come after they signed out", async () => {
  const [answer, role] = [later<{ status: "done"; value: string }>(), later<boolean>()];
  const read = vi.fn(() => answer.promise);
  api.mayActAsPlatformAdmin.mockReturnValue(role.promise);
  const { result, rerender } = renderHook(() => ({
    page: useStaffRead("business-1", read),
    may: useMayActAsPlatformAdmin(),
  }));
  auth.session = { status: "guest", user: null };
  rerender();
  await act(async () => {
    answer.settle({ status: "done", value: "for staff-1" });
    role.settle(true);
  });
  expect(result.current.page.loaded).toBeNull();
  expect(result.current.may).toBeNull();
  expect(read).toHaveBeenCalledTimes(1);
});

it("keeps what is shown while it reads the same thing again", async () => {
  const again = later<{ status: "done"; value: string }>();
  const read = vi
    .fn<() => Promise<{ status: "done"; value: string }>>()
    .mockResolvedValueOnce({ status: "done", value: "first" })
    .mockReturnValueOnce(again.promise);
  const { result } = renderHook(() => useStaffRead("business-1", read));
  await act(async () => {});
  act(() => result.current.reload());
  expect(result.current.loaded).toEqual({ status: "done", value: "first" });
  await act(async () => again.settle({ status: "done", value: "second" }));
  expect(result.current.loaded).toEqual({ status: "done", value: "second" });
});
