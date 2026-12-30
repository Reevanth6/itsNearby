import { act, cleanup, fireEvent, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategory, OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, button, read, renderEdit, said, wrote } from "./edit-page-kit";
import { aPgCategory, aRentalCategory, aServiceCategory } from "./editor-fixtures";
import { press, type } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import type { BusinessWords } from "../../business-words";
import { aBranch } from "../../fixtures";
import { aService } from "../catalog-fixtures";
import { anEditor, anOwner } from "../catalog-test-kit";

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1", offerId: "offer-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog/offer-1",
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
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

// BUG-054, DEC-112: the edit page speaks of a service, an item for rent or a room type, by its
// category; what the person may do, and what the page can't read, in the words of the business.

const wordsOf = (kind: BusinessWords["kind"]): BusinessWords => ({ kind, isStay: kind === "stay" });
const tick = (label: string) => act(async () => fireEvent.click(screen.getByLabelText(label)));

/** Something of a SERVICE category, its rent by the day and its details confirmed long ago. */
const saved = (overrides: Parameters<typeof aService>[0] = {}) =>
  aService({
    id: "offer-1",
    categoryId: "category-1",
    price: { ...aFan().price, type: "FIXED", amount: 400, unit: "day", unitKn: "ದಿನ" },
    ...overrides,
  });

async function openEdit(
  offer: ProviderOffer,
  category: OfferCategory,
  { business = anOwner(), words = wordsOf("general") } = {},
) {
  offers.readOffer.mockResolvedValue(read(offer));
  detail.readOfferCategory.mockResolvedValue({
    status: "found",
    value: { ...category, id: "category-1" },
  });
  await renderEdit(business, undefined, words);
}

beforeEach(() => {
  auth.session = signedIn();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  for (const mock of [detail.readOfferCategory, ...Object.values(offers)]) mock.mockReset();
});

describe("the edit form in the words of its category", () => {
  it.each([
    ["a service", aServiceCategory(), "Edit a service", "Service", "Service details", "service"],
    [
      "an item for rent",
      aRentalCategory(),
      "Edit an item for rent",
      "For rent",
      "Rental details",
      "rental",
    ],
    ["a room type", aPgCategory(), "Edit a room type", "Room", "Room details", "room"],
  ])("speaks of %s", async (_, category, title, kind, details, noun) => {
    await openEdit(saved({ description: "As it was" }), category);

    expect(document.title).toMatch(new RegExp(`^${title} – `));
    expect(screen.getByText(`Kind: ${kind}`)).toBeVisible();
    const group = screen.getByRole("group", { name: details });
    expect(screen.getByLabelText("Your own code (optional)")).toBeVisible();
    await type("Description (optional)", "New words");
    expect(
      within(group).getByText(`Saving confirms the ${noun} details as correct today.`),
    ).toBeVisible();
  });

  it.each([
    [
      "an item for rent",
      aRentalCategory(),
      "The brand and model decide which item it is. Changing either lists it as a different item.",
      "You changed its brand or model. Saving lists it as a different item.",
    ],
    [
      "a room saved with a brand",
      aPgCategory(),
      "The brand and model decide which room it is. Changing either lists it as a different room.",
      "You changed its brand or model. Saving lists it as a different room.",
    ],
  ])("says what another brand means for %s", async (_, category, hint, changed) => {
    await openEdit(saved({ brand: "Honda" }), category);
    const group = screen.getByRole("group", { name: "Brand and model" });
    expect(within(group).getByText(hint)).toBeVisible();

    await type("Brand (optional)", "TVS");

    expect(button("Save changes")).toHaveAccessibleDescription(expect.stringContaining(changed));
  });

  it.each([
    ["a service", aServiceCategory(), 0],
    ["a room type", aPgCategory(), 0],
    ["an item for rent", aRentalCategory(), 1],
  ])(
    "asks %s saved without a brand for one only where it takes one",
    async (_, category, boxes) => {
      await openEdit(saved(), category);

      expect(screen.queryAllByLabelText("Brand (optional)")).toHaveLength(boxes);
      expect(screen.queryAllByLabelText("Model (optional)")).toHaveLength(boxes);
    },
  );

  it.each([
    ["an item for rent", aRentalCategory(), {}, "Another item"],
    ["a service saved with a brand", aServiceCategory(), {}, "Another service"],
    [
      "a room saved with a brand",
      aPgCategory(),
      { stay_sharing: "DOUBLE", stay_for: "MEN" },
      "Another room",
    ],
  ])(
    "says a taken brand and model at the brand of %s",
    async (_, category, attributes, another) => {
      await openEdit(saved({ brand: "Honda", attributes }), category);
      offers.updateOffer.mockResolvedValue({
        status: "invalid",
        fields: [{ field: "catalogItemId", code: "conflict" }],
      });
      await type("Brand (optional)", "TVS");
      await press("Save changes");

      expect(screen.getByLabelText("Brand (optional)")).toHaveAccessibleDescription(
        expect.stringContaining(`${another} at this branch already has this brand and model.`),
      );
    },
  );

  it("says that a rental's details were confirmed as a rental's", async () => {
    await openEdit(saved(), aRentalCategory());
    offers.confirmOffer.mockResolvedValue(wrote(saved({ version: 6 })));

    await press("Details still correct");

    expect(said().textContent).toMatch(/^Rental details confirmed for /);
  });

  it("says a blocked publish's check of the category in the category's words", async () => {
    await openEdit(saved({ status: "DRAFT" }), aPgCategory());
    await tick("Double");
    await tick("Men");
    offers.updateOffer.mockResolvedValue(wrote(saved({ status: "DRAFT", version: 6 })));
    offers.changeOfferStatus.mockResolvedValue({
      status: "blocked",
      fields: [{ field: "categoryId", code: "category_not_available" }],
    });
    await press("Save and publish");

    expect(screen.getByText("Its category doesn't take rooms now.")).toBeVisible();
  });
});

describe("the details as text", () => {
  it("shows a suspended item for rent in its own words, with its brand", async () => {
    await openEdit(saved({ status: "SUSPENDED", brand: "Honda", sku: "ACT-1" }), aRentalCategory());

    expect(screen.getByRole("group", { name: "Rental details" })).toBeVisible();
    const brand = screen.getByRole("group", { name: "Brand and model" });
    expect(within(brand).getByText("Honda")).toBeVisible();
    expect(screen.getByText("Your own code").closest("div")).toHaveTextContent(/ACT-1$/);
  });

  it("says that the category takes no more of them, in the category's words", async () => {
    const pg = aPgCategory();
    await openEdit(saved(), { ...pg, rules: { ...pg.rules, isRestricted: true } });

    expect(screen.getByText(/^Its category no longer takes rooms, so it can't be/)).toBeVisible();
  });
});

describe("the edit page in the words of its business", () => {
  it("says what this person may not do of what the business lists", async () => {
    provider.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch()],
    });
    await openEdit(saved(), aServiceCategory(), {
      business: { ...anEditor(), roles: ["BRANCH_VIEWER"] },
      words: wordsOf("rental"),
    });

    expect(screen.getByText(/permission to manage items for rent\.$/)).toBeVisible();
  });

  it("speaks of the business's kind where the category is gone", async () => {
    offers.readOffer.mockResolvedValue(read(saved()));
    detail.readOfferCategory.mockResolvedValue({ status: "gone" });
    await renderEdit(anOwner(), undefined, wordsOf("stay"));

    expect(document.title).toMatch(/^Edit a room type – /);
    expect(screen.getByText(/^Its category no longer takes rooms, so it can't be/)).toBeVisible();
  });

  it("says that it wasn't found, or couldn't be read, in the business's words", async () => {
    offers.readOffer.mockResolvedValue({ status: "not-found" });
    await renderEdit(anOwner(), undefined, wordsOf("rental"));
    expect(screen.getByRole("alert")).toHaveTextContent(
      "This item wasn't found. It may have been deleted.",
    );
    cleanup();
    offers.readOffer.mockResolvedValue({ status: "unavailable" });
    await renderEdit(anOwner(), undefined, wordsOf("stay"));
    expect(screen.getByRole("alert")).toHaveTextContent(
      "We couldn't load this room type. Try again.",
    );
  });

  it("says the limit on a business's own items in the business's words", async () => {
    await openEdit(saved({ brand: "Honda" }), aRentalCategory());
    offers.updateOffer.mockResolvedValue({ status: "refused", code: "item_limit_reached" });
    await type("Brand (optional)", "TVS");
    await press("Save changes");

    expect(
      screen.getByText(/^Your business has reached its limit of its own products and services\./),
    ).toBeVisible();
  });

  it("names a group taken from the saved version as its legend does", async () => {
    await openEdit(saved({ sku: "ACT-1" }), aRentalCategory());
    offers.updateOffer.mockResolvedValue({ status: "conflict" });
    offers.readOffer.mockResolvedValue(read(saved({ sku: "ACT-2", version: 6 })));
    await type("Your own code (optional)", "ACT-3");
    await press("Save changes");

    await press("Use the saved version");

    expect(said().textContent).toContain("Your own code");
    expect(said().textContent).not.toContain("SKU");
  });
});
