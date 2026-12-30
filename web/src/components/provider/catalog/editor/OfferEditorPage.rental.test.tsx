import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aRentalCategory } from "./editor-fixtures";
import { press, renderNew, savedOffer, type } from "./editor-page-kit";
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
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog/new",
  useRouter: () => ({ push: route.push, replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams("categoryId=category-9&title=Hidden"),
}));
const provider = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  readBranch: vi.fn(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => provider);
const taxonomy = vi.hoisted(() => ({
  getCategories: vi.fn<(lang: string, filter?: CategoryFilter) => Promise<Lookup<Category[]>>>(),
  getClusters: vi.fn<() => Promise<Lookup<Cluster[]>>>(),
  MAX_CATEGORY_QUERY_LENGTH: 60,
}));
vi.mock("@/lib/api", () => taxonomy);
const facts = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => facts);
const detail = vi.hoisted(() => ({
  readOfferCategory: vi.fn<(id: string, locale: string) => Promise<OfferCategoryRead>>(),
}));
vi.mock("@/lib/offer-category", () => detail);
const offers = vi.hoisted(() => ({
  createOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  createOffer: offers.createOffer,
}));

beforeEach(() => {
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
});

afterEach(() => {
  cleanup();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
});

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  provider.readBranch.mockReset();
  taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [] });
  taxonomy.getClusters.mockReset().mockResolvedValue({ status: "found", value: [] });
  facts.readCategoryFacts.mockReset().mockResolvedValue({
    status: "found",
    name: "Self-drive rentals",
    takesOffers: true,
    kind: "rental",
  });
  detail.readOfferCategory
    .mockReset()
    .mockResolvedValue({ status: "found", value: aRentalCategory() });
  offers.createOffer.mockReset().mockResolvedValue(savedOffer());
});

// ST-110 (RENT-02, DEC-085; design §3): adding a rental. The rent, its period and the terms go as
// the price, its unit and the category's attributes.

const click = (label: string) => act(async () => fireEvent.click(screen.getByLabelText(label)));
const choose = (label: string, value: string) =>
  act(async () => fireEvent.change(screen.getByLabelText(label), { target: { value } }));
const legends = () =>
  [...document.querySelectorAll(".offer-group > legend")].map((legend) => legend.textContent);
const sent = () => JSON.parse(JSON.stringify(offers.createOffer.mock.calls[0]?.[0])) as unknown;

async function openRental() {
  await renderNew(anOwner({ categoryIds: ["category-rentals"] }));
  await press("Choose Self-drive rentals");
}

async function fillScooter() {
  await openRental();
  await type(/^Name \(Required\)/, "Honda Activa 6G");
  await click("Day");
  await type(/^Rent \(₹\)/, "400");
}

describe("adding a rental", () => {
  it("starts with the name, the rent and what to bring, and offers no other price", async () => {
    await openRental();

    expect(legends().slice(0, 4)).toEqual([
      "Category",
      "Name",
      "Rent",
      "What the customer must bring",
    ]);
    for (const label of ["Fixed price", "Per hour", "Price on enquiry", "Per (optional)"])
      expect(screen.queryByLabelText(label)).toBeNull();
    // The terms are drawn once, not again as plain details.
    expect(screen.getAllByLabelText(/driving licence/i)).toHaveLength(1);
    expect(screen.getByText(/never takes a deposit/)).toBeInTheDocument();
  });

  it("sends the rent, its period in both languages and only the terms given", async () => {
    await fillScooter();
    await type("Shortest rental (optional)", "2");
    await choose("Counted in", "DAY");
    await type("Deposit (optional)", "₹2,000, returned the same day");
    await click("Driving licence");
    await click("Address proof");
    await click("Address proof");
    await type("Anything else (optional)", "Original licence, not a photo");
    expect(screen.getByText(/^Customers will see/)).toHaveTextContent("₹400 / day");

    await press("Save as draft");

    expect(sent()).toMatchObject({
      priceType: "FIXED",
      priceAmount: 400,
      priceMaxAmount: null,
      priceUnit: "day",
      priceUnitKn: "ದಿನ",
      attributes: {
        rental_min: 2,
        rental_min_period: "DAY",
        rental_deposit: "₹2,000, returned the same day",
        rental_driving_licence: true,
        rental_bring: "Original licence, not a photo",
      },
    });
    const { attributes } = sent() as { attributes: object };
    expect(Object.keys(attributes)).not.toContain("rental_address_proof");
  });

  it("says a rent can be more, and takes that back", async () => {
    await fillScooter();
    await click("This is the lowest rent; it can be more");
    expect(screen.getByText(/^Customers will see/)).toHaveTextContent("Starting at ₹400 / day");
    await click("This is the lowest rent; it can be more");
    expect(screen.getByText(/^Customers will see/)).not.toHaveTextContent("Starting at");
  });

  it("asks for the period and the shortest rental's other half, and sends nothing", async () => {
    await openRental();
    await type(/^Name \(Required\)/, "Honda Activa 6G");
    await type(/^Rent \(₹\)/, "400");
    await type("Shortest rental (optional)", "2");

    await press("Save as draft");

    expect(offers.createOffer).not.toHaveBeenCalled();
    expect(screen.getAllByText(/Choose hour, day, week or month\./).length).toBeGreaterThan(0);
    expect(screen.getByLabelText("Counted in")).toBeInvalid();
    // The summary names the fields as this form does.
    expect(screen.getByText(/Per: /)).toBeInTheDocument();
  });
});
