import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import { anOffer } from "../catalog-fixtures";
import { later } from "../catalog-test-kit";
import { useEditWrites } from "./useEditWrites";

// ST-053 slice e3a (design §43.11 items 10, 11 and 14; D-E3-5, S-75, S-105): the edit page's
// calls go one at a time; a thrown call reads as no answer; a confirm with no answer is sent again
// with its own key only at the same part and version.

vi.mock("../../ProviderLocale", () => ({
  useProviderLocale: () => ({ session: { user: { id: "user-1" } } }),
}));
const offers = vi.hoisted(() => ({
  readOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<ProviderOffer>>>(),
  updateOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
  confirmOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
  changeOfferStatus: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<ProviderOffer>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  ...offers,
}));

const AT = { id: "offer-1", version: 5 };

beforeEach(() => {
  for (const call of Object.values(offers)) call.mockReset();
});

describe("useEditWrites", () => {
  it("answers null to a call while another is out, and names what is out", async () => {
    const read = later<OfferOutcome<ProviderOffer>>();
    offers.readOffer.mockReturnValue(read.promise);
    const { result } = renderHook(() => useEditWrites());
    let first: Promise<unknown> = Promise.resolve();
    act(() => {
      first = result.current.read("offer-1");
    });
    expect(result.current.sending).toBe("read");
    expect(result.current.isOut()).toBe(true);
    expect(await result.current.save(AT, {})).toBeNull();
    expect(await result.current.publish(AT)).toBeNull();
    expect(await result.current.confirm("price", AT)).toBeNull();
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(offers.confirmOffer).not.toHaveBeenCalled();
    await act(async () => read.settle({ status: "found", value: anOffer() }));
    await expect(first).resolves.toMatchObject({ status: "found" });
    expect(result.current.sending).toBeNull();
    expect(result.current.isOut()).toBe(false);
  });

  it("reads a call that throws as no answer, and frees the flag", async () => {
    offers.changeOfferStatus.mockRejectedValue(new Error("network"));
    const { result } = renderHook(() => useEditWrites());
    let answer: unknown;
    await act(async () => {
      answer = await result.current.publish(AT);
    });
    expect(answer).toEqual({ status: "unavailable" });
    expect(result.current.isOut()).toBe(false);
  });

  it("sends a held confirm again only at the same part and version", async () => {
    offers.confirmOffer.mockResolvedValue({ status: "offline" });
    const { result } = renderHook(() => useEditWrites());
    const keyOf = (index: number) => offers.confirmOffer.mock.calls[index]![2];
    await act(async () => void (await result.current.confirm("price", AT)));
    await act(async () => void (await result.current.confirm("price", AT)));
    expect(keyOf(1)).toBe(keyOf(0));
    await act(async () => void (await result.current.confirm("price", { ...AT, version: 6 })));
    expect(keyOf(2)).not.toBe(keyOf(1));
    await act(
      async () => void (await result.current.confirm("stock", { ...AT, version: 6 }, "IN_STOCK")),
    );
    expect(keyOf(3)).not.toBe(keyOf(2));
    expect(offers.confirmOffer.mock.calls[3]![1]).toEqual({
      fields: ["STOCK"],
      stockStatus: "IN_STOCK",
    });
  });

  it("drops the held confirm on a definite answer", async () => {
    offers.confirmOffer
      .mockResolvedValueOnce({ status: "offline" })
      .mockResolvedValueOnce({ status: "refused", code: "other" })
      .mockResolvedValueOnce({ status: "offline" });
    const { result } = renderHook(() => useEditWrites());
    const keyOf = (index: number) => offers.confirmOffer.mock.calls[index]![2];
    for (let index = 0; index < 3; index += 1)
      await act(async () => void (await result.current.confirm("price", AT)));
    expect(keyOf(1)).toBe(keyOf(0));
    expect(keyOf(2)).not.toBe(keyOf(1));
  });
});
