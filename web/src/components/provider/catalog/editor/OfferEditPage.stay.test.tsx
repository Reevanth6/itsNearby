import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, read, renderEdit, sentBody, wrote } from "./edit-page-kit";
import { aPgCategory } from "./editor-fixtures";
import { press } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { anOwner } from "../catalog-test-kit";

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const route = vi.hoisted(() => ({ push: vi.fn<(href: string) => void>() }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1", offerId: "offer-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog/offer-1",
  useRouter: () => ({ push: route.push, replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
}));
const provider = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  readBranch: vi.fn(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => provider);
const detail = vi.hoisted(() => ({
  readOfferCategory: vi.fn<(id: string, locale: string) => Promise<OfferCategoryRead>>(),
}));
vi.mock("@/lib/offer-category", () => detail);
const offers = vi.hoisted(() => ({
  readOffer: vi.fn<(id: string) => Promise<OfferOutcome<ProviderOffer>>>(),
  updateOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
  confirmOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
  changeOfferStatus: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<ProviderOffer>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  ...offers,
}));

const room = (overrides: Parameters<typeof aFan>[0] = {}) =>
  aFan({
    kind: "SERVICE",
    title: "Double sharing room",
    brand: null,
    model: null,
    stock: null,
    serviceDetails: { confirmedAt: "2026-12-20T08:00:00Z", freshness: "FRESH" },
    attributes: {
      stay_sharing: "DOUBLE",
      stay_for: "MEN",
      stay_food: true,
      rental_min: 1,
      rental_min_period: "MONTH",
    },
    price: { ...aFan().price, amount: 8500, unit: "month", unitKn: "ತಿಂಗಳು" },
    ...overrides,
  });

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  detail.readOfferCategory
    .mockReset()
    .mockResolvedValue({ status: "found", value: aPgCategory({ id: "category-1" }) });
  offers.readOffer.mockReset().mockResolvedValue(read(room()));
  offers.updateOffer.mockReset();
  offers.confirmOffer.mockReset();
  offers.changeOfferStatus.mockReset();
});

// ST-114: editing a kind of room. Its facts go with the service's details, under their one stamp.

const tick = (label: string) => act(async () => fireEvent.click(screen.getByLabelText(label)));

describe("editing a room type", () => {
  it("shows what is saved, and sends its facts alone when one changed", async () => {
    offers.updateOffer.mockResolvedValue(wrote(room({ version: 6 })));
    await renderEdit(anOwner());

    expect(screen.getByLabelText("Double")).toBeChecked();
    expect(screen.getByLabelText("Men")).toBeChecked();
    expect(screen.getByLabelText("Food")).toBeChecked();
    expect(screen.getAllByText("Shortest stay and deposit")).toHaveLength(1);
    expect(screen.queryByText("Add each kind of room once, not every room.")).toBeNull();
    await tick("Food");
    await tick("Wi-Fi");
    await press("Save changes");

    expect(sentBody(offers.updateOffer.mock.calls[0]!)).toEqual({
      attributes: {
        stay_sharing: "DOUBLE",
        stay_for: "MEN",
        stay_wifi: true,
        rental_min: 1,
        rental_min_period: "MONTH",
      },
    });
  });

  it("draws a brand only when the room was saved with one, and leaves it as it is", async () => {
    await renderEdit(anOwner());
    expect(screen.queryByLabelText(/^Brand/)).toBeNull();
    cleanup();
    for (const saved of [{ brand: "Nest" }, { model: "A1" }]) {
      offers.readOffer.mockResolvedValue(read(room(saved)));
      await renderEdit(anOwner());
      expect(screen.getByLabelText(/^Brand/)).toHaveValue(saved.brand ?? "");
      expect(screen.queryByText(/no longer apply/)).toBeNull();
      offers.updateOffer.mockClear().mockResolvedValue(wrote(room({ ...saved, version: 6 })));
      await tick("Food");
      await press("Save changes");
      expect(sentBody(offers.updateOffer.mock.calls[0]!)).not.toHaveProperty("newItem");
      cleanup();
    }
  });
});
