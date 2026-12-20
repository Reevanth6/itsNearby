import { renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { useCallGuard } from "./use-call-guard";

// ST-053 slice f (design §30.1 item 3, security S-48): the guard every provider write carries.

const locale = vi.hoisted(() => ({ session: { user: { id: "user-1" } as { id: string } | null } }));
vi.mock("./ProviderLocale", () => ({ useProviderLocale: () => ({ session: locale.session }) }));

beforeEach(() => {
  locale.session = { user: { id: "user-1" } };
});

describe("useCallGuard", () => {
  it("names the signed-in person, with a signal that aborts when the page goes", () => {
    const { result, unmount } = renderHook(() => useCallGuard());
    const guard = result.current();
    expect(guard.userId).toBe("user-1");
    expect(guard.signal.aborted).toBe(false);
    unmount();
    expect(guard.signal.aborted).toBe(true);
  });

  it("names nobody when no one is signed in, so auth.ts sends nothing", () => {
    locale.session = { user: null };
    const { result } = renderHook(() => useCallGuard());
    expect(result.current().userId).toBe("");
  });

  it("names the person signed in now, not the one the page started with", () => {
    const { result, rerender } = renderHook(() => useCallGuard());
    locale.session = { user: { id: "user-2" } };
    rerender();
    expect(result.current().userId).toBe("user-2");
  });
});
