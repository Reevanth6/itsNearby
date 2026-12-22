import { act, renderHook } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import { useOfferEditor } from "./useOfferEditor";

// ST-053 slice e2 (design §41.10 "Saving", S-94): the hook's own edge, which the page never
// offers. Try again sends only an attempt that was held; with none, it sends nothing.

vi.mock("../../use-call-guard", () => ({
  useCallGuard: () => () => ({ signal: new AbortController().signal, userId: "user-1" }),
}));
const offers = vi.hoisted(() => ({
  createOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  createOffer: offers.createOffer,
}));

describe("useOfferEditor", () => {
  it("sends nothing on Try again when no attempt was held", async () => {
    const onSaved = vi.fn();
    const { result } = renderHook(() =>
      useOfferEditor({ branchId: "branch-1", locale: "en", startCategoryId: null, onSaved }),
    );
    await act(() => result.current.tryAgain());
    expect(offers.createOffer).not.toHaveBeenCalled();
    expect(onSaved).not.toHaveBeenCalled();
  });
});
