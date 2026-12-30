import { act, cleanup, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, button, read, renderEdit, said, sentBody, wrote } from "./edit-page-kit";
import { aCategory, aServiceCategory } from "./editor-fixtures";
import { press, probe, type } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { aService } from "../catalog-fixtures";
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

const fans = aCategory({ id: "category-1" });
const SCOPE = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };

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

const BRAND = /^Brand/;
/** A group's line as the summary words it: its name isolated (S-109). */
const line = (group: string, rest: string) => `\u2068${group}\u2069${rest}`;
const IDENTITY = "What makes it this product";
const CHANGED = "You changed what makes it this product. Saving lists it as a different product.";

// ST-053 slice e3b, editing what makes it this product (design §43.11; D-E3-3, D-E3-11, E3-UX6;
// §43.3's identity row): `newItem` sent whole with the names shown, its 409 and item limit, its
// stamp for a service, and its rebase.
describe("what makes it this product (D-E3-3, E3-UX6)", () => {
  it("D-E3-3: a brand change sends newItem whole, with the names shown", async () => {
    offers.updateOffer.mockResolvedValue(wrote(aFan({ brand: "Usha", version: 6 })));
    await renderEdit(anOwner());
    await type(BRAND, "Usha");
    await press("Save changes");
    expect(sentBody(offers.updateOffer.mock.calls[0]!)).toEqual({
      newItem: { brand: "Usha", model: "Hill 1200", attributes: { fabric: "COTTON_SILK" } },
      titleOverride: "Ceiling fan",
      titleOverrideKn: null,
    });
  });

  it("E3-UX6: the hint is always there; a change adds a sentence Save names", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    await renderEdit(anOwner());
    const identity = screen.getByRole("group", { name: "What makes it this product" });
    expect(within(identity).getByText(/^The brand, model and these details decide/)).toBeVisible();
    // E3b-UX-m3: every identity input is described by the hint, so Tab hears it.
    for (const label of [BRAND, /^Model/, /^Fabric/])
      expect(screen.getByLabelText(label)).toHaveAccessibleDescription(
        expect.stringContaining("Changing any of them lists it as a different product."),
      );
    expect(screen.getByLabelText(/^SKU/)).not.toHaveAccessibleDescription(/different product/);
    expect(screen.queryByText(CHANGED)).toBeNull();
    await type(BRAND, "Usha");
    expect(screen.getByText(CHANGED)).toBeVisible();
    for (const name of ["Save changes", "Save and publish"])
      expect(button(name)).toHaveAccessibleDescription(expect.stringContaining(CHANGED));
    await type(BRAND, "Breeze");
    expect(screen.queryByText(CHANGED)).toBeNull();
  });

  it("E3-UX6 d: a 409 on the item is drawn at the brand, in edit's words", async () => {
    offers.updateOffer.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "catalogItemId", code: "conflict" }],
    });
    await renderEdit(anOwner());
    await type(BRAND, "Usha");
    await press("Save changes");
    const words =
      "Another product or service at this branch already has this brand, model and details. " +
      "Change one of them, or edit that one from your list.";
    expect(screen.getByLabelText(BRAND)).toHaveAccessibleDescription(
      expect.stringContaining(words),
    );
    await press(new RegExp(`^Brand.*${words.slice(0, 20)}`));
    expect(screen.getByLabelText(BRAND)).toHaveFocus();
  });

  it("the item limit says so", async () => {
    offers.updateOffer.mockResolvedValue({ status: "refused", code: "item_limit_reached" });
    await renderEdit(anOwner());
    await type(BRAND, "Usha");
    await press("Save changes");
    expect(screen.getByText(/^Your business has reached its limit/)).toBeVisible();
  });

  it("the page checks the brand before it is sent", async () => {
    await renderEdit(anOwner());
    await type(BRAND, "B".repeat(61));
    await press("Save changes");
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(screen.getByLabelText(BRAND)).toHaveAccessibleDescription(expect.stringContaining("60"));
  });

  it("DEC-112: a service's saved brand is drawn, in a service's words, and can go", async () => {
    const yoga = aService({ id: "offer-1", categoryId: "category-yoga", brand: "Prana" });
    offers.readOffer.mockResolvedValue(read(yoga));
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    offers.updateOffer.mockResolvedValue(wrote({ ...yoga, brand: null, version: 6 }));
    await renderEdit(anOwner());
    expect(screen.getByRole("group", { name: "What makes it this service" })).toBeVisible();
    expect(
      screen.getByText(/^The brand, model and these details decide which service it is\./),
    ).toBeVisible();
    await type(BRAND, "");
    expect(screen.getByLabelText(BRAND)).toHaveValue("");
    await press("Save changes");
    expect(sentBody(offers.updateOffer.mock.calls[0]!)).toMatchObject({ newItem: { brand: null } });
  });

  it("D-E3-11: a service's identity change confirms its details", async () => {
    const yoga = aService({ id: "offer-1", categoryId: "category-yoga", brand: "Prana" });
    offers.readOffer.mockResolvedValue(read(yoga));
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    offers.updateOffer.mockResolvedValue(wrote({ ...yoga, brand: "Shanti", version: 6 }));
    await renderEdit(anOwner());
    const details = screen.getByRole("group", { name: "Service details" });
    expect(within(details).getByRole("button", { name: "Details still correct" })).toBeVisible();
    await type(BRAND, "Shanti");
    expect(
      within(details).getByText("Saving confirms the service details as correct today."),
    ).toBeVisible();
    expect(button("Save changes")).toHaveAccessibleDescription(
      expect.stringContaining("different service"),
    );
    await press("Save changes");
    const notice = probe.store!.takeSaved(SCOPE);
    expect(notice?.outcome === "edited" && notice.confirmed).toEqual(["details"]);
  });

  it("a 412 with the brand changed elsewhere keeps mine, flagged, and offers theirs", async () => {
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(aFan({ brand: "Orient", version: 6 })));
    await type(BRAND, "Usha");
    await press("Save changes");
    const summary = screen.getByRole("group", {
      name: "This was changed elsewhere while you had it open.",
    });
    const kept = line(IDENTITY, ": changed elsewhere. Your version is kept – check it, then save.");
    await act(async () => within(summary).getByRole("button", { name: kept }).click());
    expect(screen.getByLabelText(BRAND)).toHaveFocus();
    expect(screen.getByLabelText(BRAND)).toHaveValue("Usha");
    await press("Use the saved version");
    expect(screen.getByLabelText(BRAND)).toHaveValue("Orient");
    expect(screen.getByLabelText(BRAND)).toHaveFocus();
  });

  it("E3b-UX-m2: a service's 412 names its identity as its legend does", async () => {
    const yoga = aService({ id: "offer-1", categoryId: "category-yoga", brand: "Isha" });
    offers.readOffer.mockResolvedValue(read(yoga));
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read({ ...yoga, brand: "Prana", version: 6 }));
    await type(BRAND, "Shanti");
    await press("Save changes");
    const summary = screen.getByRole("group", {
      name: "This was changed elsewhere while you had it open.",
    });
    const kept = line(
      "What makes it this service",
      ": changed elsewhere. Your version is kept – check it, then save.",
    );
    expect(within(summary).getByRole("button", { name: kept })).toBeVisible();
    offers.updateOffer.mockResolvedValue(wrote({ ...yoga, brand: "Prana", version: 7 }));
    await press("Use the saved version");
    expect(said().textContent).toContain("What makes it this service");
  });

  it("a suspended service shows what makes it this service, as text", async () => {
    const yoga = aService({ id: "offer-1", categoryId: "category-yoga", status: "SUSPENDED" });
    offers.readOffer.mockResolvedValue(read({ ...yoga, brand: "Prana" }));
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    await renderEdit(anOwner());
    const identity = () => screen.queryByRole("group", { name: "What makes it this service" });
    expect(within(identity()!).getByText("Prana")).toBeVisible();
    expect(screen.queryByLabelText(BRAND)).toBeNull();
    cleanup();
    // With no brand and no such detail there is nothing to say (DEC-112).
    offers.readOffer.mockResolvedValue(read(yoga));
    await renderEdit(anOwner());
    expect(screen.getByRole("group", { name: "Service details" })).toBeVisible();
    expect(identity()).toBeNull();
  });
});
