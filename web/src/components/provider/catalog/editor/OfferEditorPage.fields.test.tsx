import { act, cleanup, fireEvent, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategory, OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aCategory, aServiceCategory, fabric } from "./editor-fixtures";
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
import { isolated } from "../catalog-text";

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

// ST-053 slice e2, the form's other fields and its ways in and out (design §41.10 "The form",
// "Saving", D-E2-7, E2-UX2, E2-UX6, E2-UX11, S-92, S-94): every text, a batch of two, a category
// read that fails or comes late, "Add another", and leaving.

const yogaCategory = aServiceCategory({ id: "category-2" });
const SCOPE = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };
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

describe("every other field", () => {
  it("takes each text the groups draw, and announces a counter only near the end", async () => {
    await renderWith([fansCategory]);
    await fillFans();
    await choose("Stock now", "IN_STOCK");
    const typed: [string | RegExp, string][] = [
      ["How many (optional)", "12"],
      ["Name in Kannada (optional)", "ಉಷಾ ಫ್ಯಾನ್"],
      ["Brand (optional)", "Usha"],
      ["Model (optional)", "Bloom"],
      ["Description in Kannada (optional)", "ಶಾಂತ"],
      [/^SKU/, "FAN-1200"],
    ];
    for (const [label, value] of typed) await type(label, value);
    for (const [label, value] of typed) expect(screen.getByLabelText(label)).toHaveValue(value);
    const quiet = screen.getAllByRole("status").filter((line) => line.textContent !== "");
    await type(/^Name \(Required\)/, "x".repeat(140));
    const announced = screen.getAllByRole("status").filter((line) => line.textContent !== "");
    expect(announced.length).toBe(quiet.length + 1);
    expect(announced.map((line) => line.textContent)).toContain("140 of 150 characters");
  });

  it("takes an upper amount, and shows a Kannada unit on Kannada pages", async () => {
    await renderWith([yogaCategory]);
    await press("Choose Yoga classes");
    await click("Starting price");
    await type(/^Starting from/, "500");
    await type("Up to (₹, optional)", "900");
    await type("Per, in Kannada (optional)", "ತಿಂಗಳು");
    await act(async () => probe.language?.choose("kn"));
    expect(screen.getByLabelText("ಇಲ್ಲಿಯವರೆಗೆ (₹, ಐಚ್ಛಿಕ)")).toHaveValue("900");
    expect(document.querySelector(".offer-preview")?.textContent).toContain("ತಿಂಗಳು");
  });

  it("changes one batch of two, leaving the other as it was", async () => {
    await renderWith([yogaCategory]);
    await press("Choose Yoga classes");
    await press("Add a batch");
    await press("Add a batch");
    const second = screen.getByRole("group", { name: "Batch 2" });
    await act(async () =>
      fireEvent.change(within(second).getByLabelText(/^Starts at/), { target: { value: "18:00" } }),
    );
    const first = screen.getByRole("group", { name: "Batch 1" });
    expect(within(first).getByLabelText(/^Starts at/)).toHaveValue("");
    expect(within(second).getByLabelText(/^Starts at/)).toHaveValue("18:00");
  });

  it("names a service's identity details, and says how many details it can't show", async () => {
    const service = aServiceCategory({
      id: "category-1",
      attributes: [fansCategory.attributes[0]!],
    });
    await renderWith([{ ...service, skipped: 2 }]);
    await press("Choose Fans");
    expect(screen.getByRole("group", { name: "What makes it this service" })).toBeVisible();
    expect(screen.getByRole("group", { name: "Details" }).textContent).toMatch(/2/);
  });
});

describe("the page's own ways in", () => {
  it("starts in the category that Add another left, and only once", async () => {
    await renderWith([fansCategory, yogaCategory]);
    cleanup();
    facts.readCategoryFacts.mockClear();
    await renderNew(anOwner({ categoryIds: ["category-1", "category-2"] }), (store) =>
      store.putStart(
        { userId: "user-1", businessId: "business-1", branchId: "branch-1" },
        "category-2",
      ),
    );
    expect(screen.getByRole("button", { name: "Add a batch" })).toBeVisible();
    expect(probe.store?.takeStart(SCOPE)).toBeNull();
    // The editor mounts once, in that category: each own category's name is read once.
    expect(facts.readCategoryFacts.mock.calls.map(([id]) => id).sort()).toEqual([
      "category-1",
      "category-2",
    ]);
  });

  it("says each field's first problem once, and a submitted form sends nothing", async () => {
    offers.createOffer.mockResolvedValueOnce({
      status: "invalid",
      fields: [
        { field: "newItem.name", code: "too_short" },
        { field: "newItem.name", code: "too_long" },
      ],
    });
    await renderWith([fansCategory]);
    await fillFans();
    await press("Save as draft");
    expect(document.querySelectorAll(".offer-summary li")).toHaveLength(2);
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveAccessibleDescription(/at least 2/);
    fireEvent.submit(document.querySelector("form")!);
    expect(offers.createOffer).toHaveBeenCalledTimes(1);
  });

  it("reads the category again on Try again", async () => {
    detail.readOfferCategory.mockResolvedValueOnce({ status: "unavailable" });
    await renderNew(anOwner());
    await press("Choose Fans");
    const reads = detail.readOfferCategory.mock.calls.length;
    await press("Try again");
    expect(detail.readOfferCategory.mock.calls.length).toBe(reads + 1);
  });

  it("leaves no notice for a person who is no longer signed in", async () => {
    auth.session = { status: "guest", user: null };
    await renderWith([fansCategory]);
    await fillFans();
    await press("Save as draft");
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1/catalog");
    expect(probe.store?.takeSaved(SCOPE)).toBeNull();
  });
});

describe("leaving", () => {
  it("asks before a dirty form is left, and keeps it on Keep editing", async () => {
    await renderWith([fansCategory]);
    await press("Choose Fans");
    expect(probe.store?.isUnsaved).toBe(true);
    const unload = new Event("beforeunload", { cancelable: true });
    window.dispatchEvent(unload);
    expect(unload.defaultPrevented).toBe(true);
    await press("Cancel");
    expect(screen.getByRole("dialog")).toBeVisible();
    await press(/^Keep/);
    expect(screen.queryByRole("dialog")).toBeNull();
    await press("Cancel");
    await press(/^Leave|^Discard/);
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1/catalog");
    expect(probe.store?.isUnsaved).toBe(false);
  });

  it("leaves a form nobody touched without asking", async () => {
    await renderWith([fansCategory]);
    await press("Cancel");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1/catalog");
  });
});

describe("labels and what each input is told (the UX and security reviews)", () => {
  it("puts a number's unit in its label, each part isolated (B4, S-100)", async () => {
    await renderWith([fansCategory]);
    await press("Choose Fans");
    const label = screen.getByLabelText<HTMLInputElement>(/Sweep/).labels?.[0];
    expect(label?.querySelector("bdi")?.textContent).toBe(
      `${isolated("Sweep")} (${isolated("mm")})`,
    );
    expect(
      screen.getByLabelText<HTMLSelectElement>(/^Fabric/).labels?.[0]?.querySelector("bdi")
        ?.textContent,
    ).toBe("Fabric");
  });

  it("tells each radio and each day the group's problem (B6)", async () => {
    await renderWith([fansCategory, yogaCategory]);
    await press("Choose Fans");
    await press("Save as draft");
    expect(screen.getByLabelText("Fixed price")).toHaveAccessibleDescription(
      /Choose how you charge\./,
    );
    await press("Change category");
    await press("Choose Yoga classes");
    await press("Add a batch");
    await press("Save as draft");
    const days = screen.getByRole("group", { name: /^Days/ });
    for (const day of within(days).getAllByRole("checkbox"))
      expect(day).toHaveAccessibleDescription("Choose at least one day.");
  });

  it("offers Not said only for a detail that isn't required (B12)", async () => {
    const yesOrNo = { ...fabric, kind: "BOOLEAN" as const, choices: [] };
    const category = aCategory({
      id: "category-1",
      attributes: [
        { ...yesOrNo, key: "remote", label: "Has a remote", isRequired: true },
        { ...yesOrNo, key: "timer", label: "Has a timer", isRequired: false },
      ],
    });
    await renderWith([category]);
    await press("Choose Fans");
    const remote = screen.getByRole("group", { name: /Has a remote/ });
    expect(within(remote).queryByLabelText("Not said")).toBeNull();
    const timer = screen.getByRole("group", { name: /Has a timer/ });
    expect(within(timer).getByLabelText("Not said")).toBeVisible();
    await press("Save as draft");
    expect(remote).toHaveAccessibleDescription(`Choose ${isolated("Has a remote")}.`);
  });

  it("counts the details a change of category cleared (B14)", async () => {
    await renderWith([fansCategory, yogaCategory]);
    await fillFans();
    await type(/Sweep/, "1200");
    await press("Change category");
    await press("Choose Yoga classes");
    const lines = screen
      .getAllByRole("status")
      .map((line) => line.textContent)
      .join(" ");
    expect(lines).toContain("2 details");
  });

  it("asks to choose the stock, not to choose (B19)", async () => {
    await renderWith([fansCategory]);
    await press("Choose Fans");
    const stock = screen.getByLabelText("Stock now");
    expect(within(stock).getAllByRole("option")[0]).toHaveTextContent("Choose stock");
  });
});
