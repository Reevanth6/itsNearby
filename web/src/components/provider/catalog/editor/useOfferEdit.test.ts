import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import { aFan, read } from "./edit-page-kit";
import { aCategory } from "./editor-fixtures";
import { useOfferEdit } from "./useOfferEdit";

// ST-053 slice e3a (S-105): the hook's own locks, for the calls no page can make. The page draws
// no Save on a read-only offer and no Try again unless held; the hook still sends nothing.

vi.mock("../../ProviderLocale", () => ({
  useProviderLocale: () => ({ session: { user: { id: "user-1" } } }),
}));
const detail = vi.hoisted(() => ({
  readOfferCategory: vi.fn<(id: string, locale: string) => Promise<OfferCategoryRead>>(),
}));
vi.mock("@/lib/offer-category", () => detail);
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

const fans = aCategory({ id: "category-1" });
const options = {
  offerId: "offer-1",
  branchId: "branch-1",
  businessId: "business-1",
  locale: "en" as const,
  canWrite: true,
  canPublish: true,
  onSaved: vi.fn(),
};

beforeEach(() => {
  for (const call of Object.values(offers)) call.mockReset();
  offers.readOffer.mockResolvedValue(read(aFan()));
  detail.readOfferCategory.mockReset();
});

async function renderRead(overrides: Partial<typeof options> = {}) {
  const drawn = renderHook(() => useOfferEdit({ ...options, ...overrides }));
  await act(async () => undefined);
  return drawn;
}

describe("useOfferEdit's locks (S-105)", () => {
  it("a save called on an offer whose category closed sends nothing", async () => {
    const closed = { ...fans, rules: { ...fans.rules, isDirectoryOnly: true } };
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: closed });
    const { result } = await renderRead();
    act(() => result.current.update({ name: "My fan" }));
    await act(async () => result.current.save(false));
    await act(async () => result.current.save(true));
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(offers.changeOfferStatus).not.toHaveBeenCalled();
  });

  it("the same save on an open category sends", async () => {
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: fans });
    offers.updateOffer.mockResolvedValue({
      status: "found",
      value: { offer: aFan(), isReplayed: false },
    });
    const { result } = await renderRead();
    act(() => result.current.update({ name: "My fan" }));
    await act(async () => result.current.save(false));
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
  });

  it("Try again with nothing held reads nothing", async () => {
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: fans });
    const { result } = await renderRead();
    act(() => result.current.tryAgain());
    await act(async () => undefined);
    expect(offers.readOffer).toHaveBeenCalledTimes(1);
  });
});

describe("useOfferEdit's guards on what the buttons hide (S-112, S-113, E3-UX-B5)", () => {
  beforeEach(() => {
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: fans });
    offers.updateOffer.mockResolvedValue({
      status: "found",
      value: { offer: aFan({ status: "DRAFT" }), isReplayed: false },
    });
    offers.confirmOffer.mockResolvedValue({
      status: "found",
      value: { offer: aFan({ version: 6 }), isReplayed: false },
    });
  });

  it("S-112: Save and publish sends nothing for someone who may not publish", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    const { result } = await renderRead({ canPublish: false });
    act(() => result.current.update({ name: "My fan" }));
    await act(async () => result.current.save(true));
    expect(offers.updateOffer).not.toHaveBeenCalled();
    await act(async () => result.current.save(false));
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
  });

  it("S-112: Save and publish sends nothing for an offer already published", async () => {
    const { result } = await renderRead();
    act(() => result.current.update({ name: "My fan" }));
    await act(async () => result.current.save(true));
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(offers.changeOfferStatus).not.toHaveBeenCalled();
  });

  it("D-E3-10: Save and publish sends nothing for an ended offer not yet renewed", async () => {
    const ended = aFan({ status: "EXPIRED", validUntil: "2020-01-31T18:29:59Z" });
    offers.readOffer.mockResolvedValue(read(ended));
    offers.changeOfferStatus.mockResolvedValue(read(aFan()));
    const { result } = await renderRead();
    act(() => result.current.update({ validUntil: "" }));
    await act(async () => result.current.save(true));
    expect(offers.updateOffer).not.toHaveBeenCalled();
    act(() => result.current.update({ amount: "2299" }));
    await act(async () => result.current.save(true));
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
    expect(offers.changeOfferStatus).toHaveBeenCalledTimes(1);
  });

  it("S-113: Still correct on a changed price sends nothing; unchanged, it sends", async () => {
    const { result } = await renderRead();
    act(() => result.current.update({ amount: "2299" }));
    await act(async () => result.current.confirm("price"));
    expect(offers.confirmOffer).not.toHaveBeenCalled();
    act(() => result.current.update({ amount: "2499" }));
    await act(async () => result.current.confirm("price"));
    expect(offers.confirmOffer).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["business_unmanaged", 0],
    ["category_directory_only", 1],
  ])("E3-UX-B5: after %s is found, Still correct sends %i times", async (code, sent) => {
    offers.updateOffer.mockResolvedValueOnce({ status: "refused", code });
    const { result } = await renderRead();
    act(() => result.current.update({ name: "My fan" }));
    await act(async () => result.current.save(false));
    expect(result.current.notice.kind).toBe("locked");
    expect(result.current.isConfirmLocked).toBe(sent === 0);
    await act(async () => result.current.confirm("price"));
    expect(offers.confirmOffer).toHaveBeenCalledTimes(sent);
  });
});
