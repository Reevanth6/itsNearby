import { act, fireEvent, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, read, renderEdit, sentBody, wrote } from "./edit-page-kit";
import { aRentalCategory } from "./editor-fixtures";
import { press, type } from "./editor-page-kit";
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

const scooter = (overrides: Parameters<typeof aFan>[0] = {}) =>
  aFan({
    kind: "SERVICE",
    title: "Honda Activa 6G",
    stock: null,
    serviceDetails: { confirmedAt: "2026-12-20T08:00:00Z", freshness: "FRESH" },
    attributes: { rental_min: 2, rental_min_period: "DAY", rental_id_proof: true },
    price: { ...aFan().price, amount: 400, unit: "day", unitKn: "ದಿನ" },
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
    .mockResolvedValue({ status: "found", value: aRentalCategory({ id: "category-1" }) });
  offers.readOffer.mockReset().mockResolvedValue(read(scooter()));
  offers.updateOffer.mockReset();
  offers.confirmOffer.mockReset();
  offers.changeOfferStatus.mockReset();
});

// ST-110 (design §3): editing a rental. The rent is under the price's stamp, the terms under the
// service details', and each is sent alone.

const sent = () => sentBody(offers.updateOffer.mock.calls[0]!);
const tick = (label: string) => act(async () => fireEvent.click(screen.getByLabelText(label)));

describe("editing a rental", () => {
  it("shows what is saved, the terms with the service details", async () => {
    await renderEdit(anOwner());

    expect(screen.getByLabelText("Day")).toBeChecked();
    expect(screen.getByLabelText(/^Rent \(₹\)/)).toHaveValue("400");
    const minimum = screen.getByLabelText("Shortest rental (optional)");
    expect(minimum).toHaveValue("2");
    expect(minimum.closest(".offer-group .offer-group")).not.toBeNull();
    expect(screen.getByLabelText(/^ID proof/)).toBeChecked();
    expect(screen.getByLabelText("Driving licence")).not.toBeChecked();
    // One stamp and one flag line for the details, not one a group.
    expect(screen.getAllByText("Shortest rental and deposit")).toHaveLength(1);
  });

  it("sends the rent alone when only the rent changed", async () => {
    offers.updateOffer.mockResolvedValue(wrote(scooter({ version: 6 })));
    await renderEdit(anOwner());
    await tick("Week");
    await type(/^Rent \(₹\)/, "2500");
    await press("Save changes");

    expect(sent()).toEqual({
      priceType: "FIXED",
      priceAmount: 2500,
      priceMaxAmount: null,
      priceUnit: "week",
      priceUnitKn: "ವಾರ",
      priceMinHours: null,
      mrpAmount: null,
    });
  });

  it("sends the terms alone when only a term changed, without the ones taken off", async () => {
    offers.updateOffer.mockResolvedValue(wrote(scooter({ version: 6 })));
    await renderEdit(anOwner());
    await tick("Driving licence");
    await tick("ID proof (such as Aadhaar or passport)");
    await press("Save changes");

    expect(sent()).toEqual({
      attributes: { rental_min: 2, rental_min_period: "DAY", rental_driving_licence: true },
    });
  });

  it("asks an offer made before for its period", async () => {
    offers.readOffer.mockResolvedValue(
      read(scooter({ price: { ...aFan().price, amount: 400, unit: null, unitKn: null } })),
    );
    await renderEdit(anOwner());
    await type(/^Rent \(₹\)/, "450");
    await press("Save changes");

    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(screen.getAllByText(/Choose hour, day, week or month\./).length).toBeGreaterThan(0);
  });
});
