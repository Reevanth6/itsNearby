import { act, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, LIST_PATH, read, renderEdit, said, sentBody, wrote } from "./edit-page-kit";
import { aCategory } from "./editor-fixtures";
import { press, probe, type } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { anOwner, later } from "../catalog-test-kit";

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

const fans = aCategory({ id: "category-1" });
const SCOPE = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };
const NAME = /^Name \(Required\)/;
const PRICE = /^Price \(₹\)/;

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  detail.readOfferCategory.mockReset().mockResolvedValue({ status: "found", value: fans });
  offers.readOffer.mockReset().mockResolvedValue(read(aFan()));
  offers.updateOffer.mockReset();
  offers.confirmOffer.mockReset();
  offers.changeOfferStatus.mockReset();
});

/** What the PATCH at `index` sent: the version it was sent at, and its body. */
const patchOf = (index = 0) => {
  const call = offers.updateOffer.mock.calls[index]!;
  return { version: (call[0] as ProviderOffer).version, body: sentBody(call) };
};
const priceAt = (amount: number, offer: Partial<ProviderOffer> = {}) =>
  aFan({ price: { ...aFan().price!, amount }, ...offer });

// ST-053 slice e3a, saving an edit (design §43.11 items 4 to 7 and 11 to 14; D-E3-1, D-E3-2,
// D-E3-4, D-E3-6; S-104, S-107; E3-UX4, E3-UX11, E3-UX12, E3-UX15).
describe("saving an edit", () => {
  it("sends only the changed name, at the version read, and leaves the edited notice", async () => {
    offers.updateOffer.mockResolvedValue(
      wrote(aFan({ title: "My fan", titleOverride: "My fan", version: 6 })),
    );
    await renderEdit(anOwner());
    await type(NAME, "  My fan ");
    await press("Save changes");
    expect(patchOf()).toEqual({ version: 5, body: { titleOverride: "My fan" } });
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
    expect(probe.store!.takeSaved(SCOPE)).toMatchObject({
      outcome: "edited",
      status: "PUBLISHED",
      isPublished: false,
      confirmed: [],
      title: { text: "My fan" },
    });
  });

  it("D-E3-4: a Kannada name sends only titleOverrideKn", async () => {
    const kannada = "ಫ್ಯಾನ್";
    offers.updateOffer.mockResolvedValue(
      wrote(aFan({ titleKn: kannada, titleOverrideKn: kannada })),
    );
    await renderEdit(anOwner());
    await type(/^Name in Kannada/, "ಫ್ಯಾನ್");
    await press("Save changes");
    expect(patchOf().body).toEqual({ titleOverrideKn: "ಫ್ಯಾನ್" });
  });

  it("a new price is sent whole, and the notice says the price was confirmed", async () => {
    offers.updateOffer.mockResolvedValue(wrote(priceAt(2299, { version: 6 })));
    await renderEdit(anOwner());
    await type(PRICE, "2299");
    await press("Save changes");
    const { body } = patchOf();
    expect(body).toEqual({
      priceType: "FIXED",
      priceAmount: 2299,
      priceMaxAmount: null,
      priceUnit: null,
      priceUnitKn: null,
      priceMinHours: null,
      mrpAmount: null,
    });
    expect(probe.store!.takeSaved(SCOPE)).toMatchObject({ confirmed: ["price"] });
  });

  it("nothing changed: says so in the status region and sends nothing", async () => {
    await renderEdit(anOwner());
    await press("Save changes");
    expect(said().textContent).toBe("Nothing has changed, so there's nothing to save.");
    await type(NAME, "Ceiling fan ");
    await press("Save changes");
    expect(offers.updateOffer).not.toHaveBeenCalled();
  });

  it("D-E3-2: the page checks the groups sent, and points at the field", async () => {
    await renderEdit(anOwner());
    await type(NAME, "");
    await press("Save changes");
    expect(offers.updateOffer).not.toHaveBeenCalled();
    await press("Name: Fill this in.");
    expect(screen.getByLabelText(NAME)).toHaveFocus();
  });

  it("a field the API refuses is drawn at the field it names", async () => {
    offers.updateOffer.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "titleOverride", code: "too_long" }],
    });
    await renderEdit(anOwner());
    await type(NAME, "Long fan");
    await press("Save changes");
    expect(screen.getByLabelText(NAME)).toHaveAttribute("aria-invalid", "true");
    expect(route.push).not.toHaveBeenCalled();
  });

  it("a 429 says try later, and nothing is read again", async () => {
    offers.updateOffer.mockResolvedValue({ status: "rate-limited", retryAfterSeconds: 30 });
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save changes");
    expect(screen.getByText(/try again in a few minutes|Try again later/i)).toBeVisible();
    expect(offers.readOffer).toHaveBeenCalledTimes(1);
  });

  it("S-102: a saved answer for another offer reads as not found", async () => {
    offers.updateOffer.mockResolvedValue(wrote(aFan({ id: "offer-9" })));
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save changes");
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
    expect(route.push).not.toHaveBeenCalled();
  });

  it("locks Save while it is out, and sends once", async () => {
    const answer = later<OfferOutcome<Written>>();
    offers.updateOffer.mockReturnValue(answer.promise);
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save changes");
    expect(said().textContent).toMatch(/Saving/);
    await press("Save changes");
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
    await act(async () => answer.settle(wrote(aFan({ title: "My fan", titleOverride: "My fan" }))));
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
  });
});

describe("answers the page drops", () => {
  it("a PATCH answered 404 reads as not found", async () => {
    offers.updateOffer.mockResolvedValue({ status: "not-found" });
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save changes");
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
  });

  it("S-102: a publish answered for another offer reads as not found", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    offers.changeOfferStatus.mockResolvedValue(read(aFan({ id: "offer-9" })));
    await renderEdit(anOwner());
    await press("Save and publish");
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
    expect(route.push).not.toHaveBeenCalled();
  });

  it("a publish answered after the page went does nothing", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    const publish = later<OfferOutcome<ProviderOffer>>();
    offers.changeOfferStatus.mockReturnValue(publish.promise);
    const drawn = await renderEdit(anOwner());
    await press("Save and publish");
    await drawn.leave();
    await act(async () => publish.settle(read(aFan())));
    expect(route.push).not.toHaveBeenCalled();
    expect(probe.store!.takeSaved(SCOPE)).toBeNull();
  });
});

describe("forced groups and the checks on what is sent (D-E3-1, D-E3-2)", () => {
  it("D-E3-1: stock the category no longer tracks is cleared and sent, untyped", async () => {
    const untracked = { ...fans, rules: { ...fans.rules, isStockTracked: false } };
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: untracked });
    offers.updateOffer.mockResolvedValue(wrote(aFan({ stock: null, version: 6 })));
    await renderEdit(anOwner());
    await press("Save changes");
    expect(said().textContent).not.toMatch(/Nothing has changed/);
    // Without it the API refuses the PATCH: a category that tracks no stock takes none (D-E3-1).
    expect(patchOf().body).toEqual({ stockStatus: null, stockQuantity: null });
  });

  it("D-E3-2: an ended offer's SKU is saved without its past end date being checked", async () => {
    const ended = aFan({ status: "EXPIRED", validUntil: "2026-01-31T18:29:59Z" });
    offers.readOffer.mockResolvedValue(read(ended));
    offers.updateOffer.mockResolvedValue(wrote({ ...ended, sku: "FAN-1201", version: 6 }));
    await renderEdit(anOwner());
    await type(/^SKU/, "FAN-1201");
    await press("Save changes");
    expect(patchOf().body).toEqual({ sku: "FAN-1201" });
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
  });

  it("D-E3-2: the end date itself, when changed, is checked", async () => {
    await renderEdit(anOwner());
    await type(/^Valid until/, "2026-01-01");
    await press("Save changes");
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(screen.getByLabelText(/^Valid until/)).toHaveAttribute("aria-invalid", "true");
  });
});

describe("a refusal that names its field", () => {
  it("is drawn in the summary as a link to that field", async () => {
    offers.updateOffer.mockResolvedValue({ status: "refused", code: "price_type_not_allowed" });
    await renderEdit(anOwner());
    await type(PRICE, "2299");
    await press("Save changes");
    const summary = screen.getByRole("group", { name: /^This wasn't saved/ });
    const link = within(summary).getByRole("button");
    await act(async () => link.click());
    const price = screen.getByRole("group", { name: /^Price/ });
    expect(price).toContainElement(document.activeElement as HTMLElement);
  });
});
