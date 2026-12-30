import { act, fireEvent, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategory, OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aCategory, aPgCategory, aRentalCategory, aServiceCategory } from "./editor-fixtures";
import { press, renderNew, type } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import type { BusinessWords } from "../../business-words";
import { aBranch } from "../../fixtures";
import { anEditor, anOwner } from "../catalog-test-kit";

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog/new",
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

// BUG-054, DEC-112: the add page speaks of a service, an item for rent or a room type, by the
// category chosen in it, and by the business until one is; a service has no brand and no model.

const wordsOf = (kind: BusinessWords["kind"]): BusinessWords => ({ kind, isStay: kind === "stay" });
const heading = () => screen.getByRole("heading", { level: 1 }).textContent;
const click = (label: string) => act(async () => fireEvent.click(screen.getByLabelText(label)));

/** An owner of a business that is all `business`, who chose `category`. */
async function openForm(category: OfferCategory, business: BusinessWords = wordsOf("general")) {
  const chosen = { ...category, id: "category-1" };
  detail.readOfferCategory.mockResolvedValue({ status: "found", value: chosen });
  await renderNew(anOwner(), undefined, business);
  await press("Choose Fans");
}

beforeEach(() => {
  auth.session = signedIn();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [] });
  taxonomy.getClusters.mockReset().mockResolvedValue({ status: "found", value: [] });
  facts.readCategoryFacts
    .mockReset()
    .mockResolvedValue({ status: "found", name: "Fans", takesOffers: true, kind: "general" });
  detail.readOfferCategory.mockReset();
  offers.createOffer.mockReset();
});

const OWN_CODE = "Your own code (optional)";

describe("the add form in the words of its category", () => {
  it.each([
    [
      "a service",
      aServiceCategory(),
      { title: "Add a service", example: "Kitchen tap repair", code: OWN_CODE },
    ],
    [
      "an item for rent",
      aRentalCategory(),
      { title: "Add an item for rent", example: "Honda Activa 6G scooter", code: OWN_CODE },
    ],
    [
      "a room type",
      aPgCategory(),
      { title: "Add a room type", example: "Double sharing room with AC", code: OWN_CODE },
    ],
    [
      "a product",
      aCategory(),
      {
        title: "Add a product or service",
        example: "Usha ceiling fan 1200 mm",
        code: "SKU – your own code (optional)",
      },
    ],
  ])("speaks of %s", async (_, category, words) => {
    await openForm(category);

    expect(heading()).toBe(words.title);
    expect(document.title).toMatch(new RegExp(`^${words.title} – `));
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveAccessibleDescription(
      expect.stringContaining(`e.g. ${words.example}`),
    );
    expect(screen.getByLabelText(words.code)).toHaveAccessibleDescription(
      words.code === OWN_CODE
        ? expect.stringContaining("the people who manage this branch do.")
        : expect.stringContaining("the people who manage this branch's products do."),
    );
  });

  it("asks a service no brand or model, and draws no empty part for them", async () => {
    await openForm(aServiceCategory());
    expect(screen.queryByLabelText(/^(Brand|Model)/)).toBeNull();
    expect(screen.queryByRole("group", { name: "What makes it this service" })).toBeNull();
  });

  it("says what an item for rent's brand and model are for", async () => {
    await openForm(aRentalCategory());

    const group = screen.getByRole("group", { name: "Brand and model" });
    expect(group).toHaveTextContent(
      "If you give both, list each model once, not every one you have.",
    );
    expect(screen.getByLabelText("Brand (optional)")).toBeVisible();
    expect(screen.getByLabelText("Model (optional)")).toBeVisible();
  });

  it("turns to a service's words, without a brand, when a MIXED category is one", async () => {
    await openForm(aCategory({ kind: "MIXED" }));
    await click("A product – something you sell");
    expect(heading()).toBe("Add a product or service");
    expect(screen.getByLabelText("Brand (optional)")).toBeVisible();

    await click("A service – work you do for customers");

    expect(heading()).toBe("Add a service");
    expect(screen.queryByLabelText("Brand (optional)")).toBeNull();
    // What its category says makes it this service is still asked.
    expect(screen.getByRole("group", { name: "What makes it this service" })).toBeVisible();
  });

  it("says why a category takes none, of what the category is for", async () => {
    const yoga = aServiceCategory();
    await openForm({ ...yoga, rules: { ...yoga.rules, isDirectoryOnly: true } });

    expect(screen.getByRole("alert")).toHaveTextContent(
      "This category lists businesses only – services can't be added in it. Choose another " +
        "category.",
    );
  });
});

describe("the add page in the words of its business", () => {
  it("speaks of the business's own kind until a category is chosen", async () => {
    await renderNew(anOwner(), undefined, wordsOf("stay"));
    expect(heading()).toBe("Add a room type");
    expect(document.title).toMatch(/^Add a room type – /);
  });

  it("tells an editor of an unmanaged business what can't be added", async () => {
    await renderNew({ ...anEditor(), managementStatus: "UNMANAGED" }, undefined, wordsOf("rental"));
    expect(heading()).toBe("Add an item for rent");
    expect(screen.getByRole("alert")).toHaveTextContent(/so items for rent can't be added\.$/);
  });
});

describe("what a refused save says", () => {
  async function saveYoga(answer: OfferOutcome<Written>) {
    offers.createOffer.mockResolvedValue(answer);
    await openForm(aServiceCategory(), wordsOf("general"));
    await click("Price on enquiry");
    await type(/^Name \(Required\)/, "Morning yoga");
    await press("Save as draft");
  }

  it("asks a service listed already for another name, at the name", async () => {
    await saveYoga({ status: "invalid", fields: [{ field: "catalogItemId", code: "conflict" }] });

    await press(
      /^This branch already lists a service with this name\. Give this one another name\./,
    );

    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveFocus();
  });

  it("says that a code is taken, whatever has it", async () => {
    await saveYoga({ status: "invalid", fields: [{ field: "sku", code: "conflict" }] });

    expect(screen.getByLabelText(OWN_CODE)).toHaveAccessibleDescription(
      expect.stringContaining("Something else at this branch already has this code."),
    );
  });

  it("says a branch's limit in the business's words, not the form's", async () => {
    await saveYoga({ status: "refused", code: "offer_limit_reached" });

    // The branch lists products too: only services deleted wouldn't be the only way.
    expect(
      screen.getByText(/^This branch has reached its limit of products and services\./),
    ).toBeVisible();
  });
});
