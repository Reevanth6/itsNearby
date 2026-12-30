import { act, cleanup, fireEvent, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategory, OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aCategory, aServiceCategory } from "./editor-fixtures";
import {
  fansCategory,
  fillFans,
  press,
  probe,
  renderNew,
  savedOffer,
  type,
} from "./editor-page-kit";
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
  facts.readCategoryFacts
    .mockReset()
    .mockResolvedValue({ status: "found", name: "Fans", takesOffers: true, kind: "general" });
  detail.readOfferCategory.mockReset().mockResolvedValue({ status: "found", value: fansCategory });
  offers.createOffer.mockReset().mockResolvedValue(savedOffer());
});

// ST-053 slice e2, the form (design §41.10 "The form", D-E2-3, D-E2-8, E2-UX2, E2-UX4, E2-UX9,
// E2-UX11; AC-e7, AC-e8; 08 G-3): what each category asks for, what a change of category clears,
// and the parts each group draws.

const yogaCategory = aServiceCategory({ id: "category-2" });
const NAMES: Record<string, string> = { "category-1": "Fans", "category-2": "Yoga classes" };

/** The owner of a business in Fans and Yoga classes, with `categories` read for those ids. */
async function renderWith(categories: OfferCategory[], branch = aBranch()) {
  provider.readBusinessBranches.mockResolvedValue({ status: "found", value: [branch] });
  facts.readCategoryFacts.mockImplementation((id) =>
    Promise.resolve({ status: "found", name: NAMES[id] ?? id, takesOffers: true, kind: "general" }),
  );
  detail.readOfferCategory.mockImplementation((id) => {
    const found = categories.find((category) => category.id === id);
    return Promise.resolve(
      found === undefined ? { status: "gone" } : { status: "found", value: found },
    );
  });
  await renderNew(anOwner({ categoryIds: categories.map((category) => category.id) }));
}

const choose = (label: string | RegExp, value: string) =>
  act(async () => fireEvent.change(screen.getByLabelText(label), { target: { value } }));
const click = (label: string | RegExp) =>
  act(async () => fireEvent.click(screen.getByLabelText(label)));
const status = () =>
  screen
    .getAllByRole("status")
    .map((line) => line.textContent)
    .join("|");

describe("what a category asks for", () => {
  it("asks a MIXED category's kind first, then draws that kind's groups", async () => {
    await renderWith([fansCategory, { ...yogaCategory, kind: "MIXED" }]);
    await press("Choose Yoga classes");
    expect(screen.getByRole("group", { name: /Is this a product or a service\?/ })).toBeVisible();
    expect(screen.queryByLabelText("Stock now")).toBeNull();
    await click("A product – something you sell");
    expect(screen.getByText("This category doesn't ask for stock.")).toBeVisible();
    await click("A service – work you do for customers");
    expect(screen.queryByText("This category doesn't ask for stock.")).toBeNull();
    expect(screen.getByRole("button", { name: "Add a batch" })).toBeVisible();
  });

  it.each([
    ["directory-only", fansCategory, { isDirectoryOnly: true }, "lists businesses only"],
    ["restricted", fansCategory, { isRestricted: true }, "We don't take products or services"],
    ["per-hour product", fansCategory, { allowedPriceTypes: ["HOURLY"] }, "take products with"],
    ["priceless service", yogaCategory, { allowedPriceTypes: [] }, "take services with a price"],
  ] as const)("says why a %s category takes no offer, and draws no field", async (...row) => {
    const [, category, rules, words] = row;
    const closed = { ...category, id: "category-1", rules: { ...category.rules, ...rules } };
    await renderWith([closed]);
    await press("Choose Fans");
    expect(screen.getByRole("alert").textContent).toContain(words);
    expect(screen.queryByLabelText(/^Name \(Required\)/)).toBeNull();
  });
});

describe("a category read", () => {
  it("says a gone category is gone, and offers Try again when it couldn't be read", async () => {
    detail.readOfferCategory.mockResolvedValueOnce({ status: "gone" });
    await renderNew(anOwner());
    await press("Choose Fans");
    expect(screen.getByText("This category is no longer available. Choose another.")).toBeVisible();
    detail.readOfferCategory.mockResolvedValueOnce({ status: "unavailable" });
    await press("Choose Fans");
    expect(screen.getByRole("alert").textContent).toContain("We couldn't load this category");
    await press("Try again");
    expect(screen.getByLabelText(/^Name \(Required\)/)).toBeVisible();
  });

  it("drops a category's answer that comes after another was chosen", async () => {
    let answerFans: (read: OfferCategoryRead) => void = () => undefined;
    await renderWith([fansCategory, yogaCategory]);
    detail.readOfferCategory.mockImplementationOnce(
      () => new Promise((resolve) => (answerFans = resolve)),
    );
    await press("Choose Fans");
    await press("Choose Yoga classes");
    await act(async () => answerFans({ status: "found", value: fansCategory }));
    expect(screen.getByRole("button", { name: "Add a batch" })).toBeVisible();
    expect(screen.queryByLabelText("Stock now")).toBeNull();
  });

  it("says what a change of category cleared in Kannada too", async () => {
    await renderWith([fansCategory, yogaCategory]);
    await act(async () => probe.language?.choose("kn"));
    await press("Fans ಆರಿಸಿ");
    await choose("ಈಗಿನ ಸ್ಟಾಕ್", "IN_STOCK");
    await press(/ವರ್ಗ ಬದಲಿಸಿ/);
    await press("Yoga classes ಆರಿಸಿ");
    expect(status()).toContain("Yoga classes");
  });

  it("still sends the held attempt when the category can't be read again meanwhile", async () => {
    offers.createOffer.mockResolvedValueOnce({ status: "offline" });
    await renderWith([fansCategory]);
    await fillFans();
    await press("Save as draft");
    detail.readOfferCategory.mockResolvedValue({ status: "unavailable" });
    await act(async () => probe.language?.choose("kn"));
    const notice = document.querySelector<HTMLElement>(".offer-unknown")!;
    await act(async () =>
      fireEvent.click(within(notice).getByRole("button", { name: "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ" })),
    );
    expect(offers.createOffer).toHaveBeenCalledTimes(2);
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1/catalog");
  });
});

describe("a change of category", () => {
  it("says what it cleared, and brings it back on the way back", async () => {
    await renderWith([fansCategory, yogaCategory]);
    await fillFans();
    await choose("Stock now", "IN_STOCK");
    await type(/^MRP/, "2,999");
    await press("Change category");
    await press("Choose Yoga classes");
    expect(status()).toContain("Changed to");
    expect(status()).toContain("Yoga classes");
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveValue("Usha ceiling fan");
    await type(/^Name \(Required\)/, "Morning yoga");
    expect(status()).not.toContain("Changed to");
    await press("Change category");
    await press("Choose Fans");
    expect(screen.getByLabelText("Stock now")).toHaveValue("IN_STOCK");
    expect(screen.getByLabelText(/^MRP/)).toHaveValue("2,999");
  });

  it("keeps what was typed when the page's language changes", async () => {
    await renderWith([fansCategory]);
    await fillFans();
    await act(async () => probe.language?.choose("kn"));
    expect(screen.getByLabelText(/^ಹೆಸರು/)).toHaveValue("Usha ceiling fan");
    expect(detail.readOfferCategory).toHaveBeenLastCalledWith("category-1", "kn");
  });
});

describe("the price", () => {
  it("draws each type's fields, and shows what customers will see", async () => {
    await renderWith([yogaCategory]);
    await press("Choose Yoga classes");
    await click("Starting price");
    await type(/^Starting from/, "500");
    expect(screen.getByLabelText("Up to (₹, optional)")).toBeVisible();
    await type(/^Per \(optional\)/, "month");
    await type("Per, in Kannada (optional)", "ತಿಂಗಳು");
    expect(document.querySelector(".offer-preview")?.textContent).toContain("Customers will see:");
    expect(screen.queryByLabelText(/^MRP/)).toBeNull();
    await click("Per hour");
    expect(screen.queryByLabelText(/^Per \(optional\)/)).toBeNull();
    await type(/^Minimum hours/, "2");
    expect(screen.getByLabelText(/^Minimum hours/)).toHaveValue("2");
    await click("Price on enquiry");
    expect(screen.queryByLabelText(/^Price per hour/)).toBeNull();
  });
});

describe("the details, names and dates", () => {
  it("draws yes-or-no and text details", async () => {
    const category = aCategory({
      id: "category-1",
      attributes: [
        {
          key: "remote",
          kind: "BOOLEAN",
          label: "Has a remote",
          unit: null,
          isRequired: false,
          isIdentity: false,
          choices: [],
        },
        {
          key: "colour",
          kind: "TEXT",
          label: "Colour",
          unit: null,
          isRequired: false,
          isIdentity: false,
          choices: [],
        },
      ],
    });
    await renderWith([category]);
    await press("Choose Fans");
    const remote = screen.getByRole("group", { name: /Has a remote/ });
    await act(async () => fireEvent.click(within(remote).getByLabelText("Yes")));
    expect(within(remote).getByLabelText("Yes")).toBeChecked();
    await type(/^Colour/, "White");
    expect(screen.getByLabelText(/^Colour/)).toHaveAccessibleDescription(/Up to 100 characters/);
  });

  it("warns about a home address only where customers see no shop", async () => {
    await renderWith([fansCategory], aBranch({ locationType: "SERVICE_AREA_ONLY" }));
    await press("Choose Fans");
    expect(screen.getByLabelText("Description (optional)")).toHaveAccessibleDescription(
      /Don't type your home address/,
    );
  });

  it("counts the characters of a description as it grows", async () => {
    await renderWith([fansCategory]);
    await press("Choose Fans");
    await type("Description (optional)", "Quiet");
    expect(screen.getByLabelText("Description (optional)")).toHaveAccessibleDescription(/5 of/);
  });

  it("says the chosen last day in words, and not when it is refused", async () => {
    await renderWith([fansCategory]);
    await fillFans();
    await type("Valid until (optional)", "2027-01-31");
    expect(
      screen.getByText(/Once published, customers see it until the end of .*2027/),
    ).toBeVisible();
    await type("Valid until (optional)", "2099-01-31");
    await press("Save as draft");
    expect(screen.queryByText(/customers see it until the end of/i)).toBeNull();
    expect(screen.getByLabelText("Valid until (optional)")).toHaveAttribute("aria-invalid", "true");
  });
});

describe("class batches (AC-e8, E2-UX11)", () => {
  it("adds a batch, focuses its days, and takes every part", async () => {
    await renderWith([yogaCategory]);
    await press("Choose Yoga classes");
    await press("Add a batch");
    const batch = screen.getByRole("group", { name: "Batch 1" });
    expect(document.activeElement?.id).toBe("offer-batch-0-days");
    await act(async () => fireEvent.click(within(batch).getAllByRole("checkbox")[0]!));
    await act(async () => fireEvent.click(within(batch).getAllByRole("checkbox")[2]!));
    await act(async () => fireEvent.click(within(batch).getAllByRole("checkbox")[0]!));
    expect(
      within(batch)
        .getAllByRole("checkbox")
        .map((box) => (box as HTMLInputElement).checked),
    ).toEqual([false, false, true, false, false, false, false]);
    await choose(/^Starts at/, "07:00");
    await choose(/^Ends at/, "08:00");
    await choose("Age group (optional)", "ADULTS");
    await choose("Level (optional)", "BEGINNER");
    await type(/^Note/, "Bring a mat");
    expect(screen.getByLabelText("Level (optional)")).toHaveValue("BEGINNER");
    expect(screen.getByLabelText(/^Note/)).toHaveValue("Bring a mat");
  });

  it("shows a batch's problems under its parts", async () => {
    await renderWith([yogaCategory]);
    await press("Choose Yoga classes");
    await press("Add a batch");
    await press("Save as draft");
    expect(screen.getByRole("group", { name: /^Days/ })).toHaveAccessibleDescription(
      "Choose at least one day.",
    );
    expect(screen.getByLabelText(/^Starts at/)).toHaveAttribute("aria-invalid", "true");
  });

  it("says a removal, moves focus to Add a batch, and stops at the most allowed", async () => {
    await renderWith([yogaCategory]);
    await press("Choose Yoga classes");
    await press("Add a batch");
    await press("Add a batch");
    await press("Remove batch 1");
    expect(status()).toContain("Batch 1 removed.");
    expect(screen.getByRole("button", { name: "Add a batch" })).toHaveFocus();
    // B9: the same words again are a new line, so a reader hears the second removal too.
    const first = screen.getByText("Batch 1 removed.");
    await press("Remove batch 1");
    expect(screen.getByText("Batch 1 removed.")).not.toBe(first);
    await press("Add a batch");
    for (let count = 1; count < 10; count += 1) await press("Add a batch");
    expect(screen.getByText("You've added 10 batches, the most allowed.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Add a batch" })).toBeNull();
    await press("Remove batch 10");
    expect(status()).toContain("Batch 10 removed.");
  });
});
