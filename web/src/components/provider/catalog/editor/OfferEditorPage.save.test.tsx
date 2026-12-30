import { act, fireEvent, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import {
  fansCategory,
  fillFans,
  leavePage,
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

// ST-053 slice e2, saving (design §41.10 "Saving", D-E2-4, D-E2-5, S-75, S-94, E2-UX3, E2-UX5,
// E2-UX13): the page's checks first, the frozen body with its key, every definite answer, and no
// answer held for Try again.

const SCOPE = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };
const LIST = "/provider/b/business-1/branches/branch-1/catalog";
const sent = (call = 0) => offers.createOffer.mock.calls[call] as [Record<string, unknown>, string];
const summary = () => document.querySelector<HTMLElement>(".offer-summary");

describe("a save the API takes", () => {
  it("sends the frozen body with a key, goes to the list, and leaves the notice", async () => {
    offers.createOffer.mockResolvedValue(savedOffer({ status: "DRAFT" }));
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    const [body, key] = sent();
    expect(Object.isFrozen(body)).toBe(true);
    expect(body).toMatchObject({ branchId: "branch-1", publish: false, priceAmount: 2499 });
    expect(key).toMatch(/.+/);
    expect(route.push).toHaveBeenCalledWith(LIST);
    expect(probe.store?.takeSaved(SCOPE)).toEqual({
      scope: SCOPE,
      title: { text: "Usha ceiling fan", lang: undefined },
      outcome: "draft",
      category: { id: "category-1", name: "Fans" },
    });
    expect(probe.store?.isUnsaved).toBe(false);
  });

  it("publishes with Save and publish, and says it is published", async () => {
    offers.createOffer.mockResolvedValue(savedOffer({ status: "PUBLISHED" }));
    await renderNew(anOwner());
    await fillFans();
    fireEvent.change(screen.getByLabelText("Stock now"), { target: { value: "IN_STOCK" } });
    await press("Save and publish");
    expect(sent()[0]).toMatchObject({ publish: true, stockStatus: "IN_STOCK" });
    expect(probe.store?.takeSaved(SCOPE)?.outcome).toBe("published");
  });

  it("leaves no notice for an answer about another branch (S-92)", async () => {
    offers.createOffer.mockResolvedValue(savedOffer({ branchId: "branch-2" }));
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(route.push).toHaveBeenCalledWith(LIST);
    expect(probe.store?.takeSaved(SCOPE)).toBeNull();
  });

  it("leaves no notice for an answer about another business (S-92)", async () => {
    offers.createOffer.mockResolvedValue(savedOffer({ businessId: "business-2" }));
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(route.push).toHaveBeenCalledWith(LIST);
    expect(probe.store?.takeSaved(SCOPE)).toBeNull();
  });
});

describe("the page's checks", () => {
  it("asks for a category first, then the fields it needs, and sends nothing", async () => {
    await renderNew(anOwner());
    await press("Save as draft");
    expect(summary()).toHaveFocus();
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "This wasn't saved. Fix 1 thing:",
    );
    await press("Category: Choose a category.");
    expect(document.activeElement?.id).toBe("offer-newItem-categoryId");
    await press("Choose Fans");
    await press("Save as draft");
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "This wasn't saved. Fix 3 things:",
    );
    expect(offers.createOffer).not.toHaveBeenCalled();
  });

  it("moves focus to a field from the summary, and checks it again as it is fixed", async () => {
    await renderNew(anOwner());
    await press("Choose Fans");
    await press("Save as draft");
    await press("Name: Fill this in.");
    expect(document.activeElement).toBe(screen.getByLabelText(/^Name \(Required\)/));
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveAccessibleDescription(
      /Fill this in\./,
    );
    await type(/^Name \(Required\)/, "Usha fan");
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "This wasn't saved. Fix 2 things:",
    );
    await type(/^Name \(Required\)/, "");
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "This wasn't saved. Fix 3 things:",
    );
  });

  it("checks again only what the last Save refused, until the next Save", async () => {
    await renderNew(anOwner());
    await fillFans();
    await type(/^Name \(Required\)/, "");
    await press("Save as draft");
    await type(/^Price \(₹\)/, "");
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "This wasn't saved. Fix 1 thing:",
    );
    await press("Save as draft");
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "This wasn't saved. Fix 2 things:",
    );
  });

  it("needs the stock to publish, not to save a draft", async () => {
    await renderNew(anOwner());
    await fillFans();
    await press("Save and publish");
    expect(
      screen.getByRole("button", { name: "Stock now: Choose the stock – it's needed to publish." }),
    ).toBeVisible();
    await press("Save as draft");
    expect(offers.createOffer).toHaveBeenCalledTimes(1);
  });
});

describe("a refusal", () => {
  it("names the fields the API refused, under each and in the summary", async () => {
    offers.createOffer.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "newItem.name", code: "contact_details_not_allowed" }],
    });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveAccessibleDescription(
      /Remove the phone number or email/,
    );
    expect(summary()).toHaveFocus();
    expect(route.push).not.toHaveBeenCalled();
  });

  it("names a refused field the form has no label for by its problem alone", async () => {
    offers.createOffer.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "newItem", code: "invalid" }],
    });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    const entries = [...(summary()?.querySelectorAll("li") ?? [])].map((li) => li.textContent);
    expect(entries).toHaveLength(1);
    expect(entries[0]).not.toContain(":");
  });

  it("points a refused price type at the price type", async () => {
    offers.createOffer.mockResolvedValue({ status: "refused", code: "price_type_not_allowed" });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    await press("This category doesn't take this kind of price. Choose another.");
    expect(document.activeElement).toBe(screen.getByLabelText("Fixed price"));
  });

  it("reads the category again when it changed since it was read", async () => {
    offers.createOffer.mockResolvedValue({ status: "refused", code: "category_restricted" });
    await renderNew(anOwner());
    await fillFans();
    const reads = detail.readOfferCategory.mock.calls.length;
    await press("Save as draft");
    expect(detail.readOfferCategory.mock.calls.length).toBe(reads + 1);
    expect(summary()?.textContent).toContain("We don't take products or services in this category");
  });

  it("says a blocked publish saved nothing, and saves a draft instead with a new key", async () => {
    offers.createOffer.mockResolvedValueOnce({
      status: "blocked",
      fields: [{ field: "status", code: "stock_missing" }],
    });
    await renderNew(anOwner());
    await fillFans();
    fireEvent.change(screen.getByLabelText("Stock now"), { target: { value: "IN_STOCK" } });
    await press("Save and publish");
    expect(within(summary()!).getByRole("heading").textContent).toBe(
      "Nothing was saved. It can't be published yet:",
    );
    await press("Save as draft instead");
    expect(sent(1)[0]).toMatchObject({ publish: false });
    expect(sent(1)[1]).not.toBe(sent(0)[1]);
    expect(route.push).toHaveBeenCalledWith(LIST);
  });

  it.each([
    ["a 413", { status: "too-large" }, "This is too long to save."],
    ["a 404", { status: "not-found" }, "This couldn't be saved."],
    [
      "the branch's limit",
      { status: "refused", code: "offer_limit_reached" },
      "reached its limit of products",
    ],
  ] as const)("words %s in the summary", async (_, refusal, words) => {
    offers.createOffer.mockResolvedValue(refusal as OfferOutcome<Written>);
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(summary()?.textContent).toContain(words);
  });

  it("asks a signed-out person to sign in again, keeping what was typed", async () => {
    offers.createOffer.mockResolvedValue({ status: "signed-out" });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(screen.getByRole("link", { name: /Sign in/ })).toBeVisible();
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveValue("Usha ceiling fan");
  });
});

describe("while it saves (B8)", () => {
  it("says Saving…, keeps focus on the button, and a second press sends nothing", async () => {
    offers.createOffer.mockReturnValueOnce(new Promise(() => {}));
    await renderNew(anOwner());
    await fillFans();
    // The region is there, empty, before the save starts, so its words are announced.
    const region = document.querySelector(".offer-actions")?.previousElementSibling;
    expect(region?.getAttribute("role")).toBe("status");
    expect(region?.textContent).toBe("");
    const save = screen.getByRole("button", { name: "Save as draft" });
    save.focus();
    await press("Save as draft");
    expect(region?.textContent).toBe("Saving…");
    expect(document.activeElement).toBe(save);
    await press("Save as draft");
    expect(offers.createOffer).toHaveBeenCalledTimes(1);
  });
});

describe("an answer after the page has gone (S-98a)", () => {
  it("leaves no notice and goes nowhere", async () => {
    let answer: (outcome: OfferOutcome<Written>) => void = () => {};
    offers.createOffer.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const drawn = await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    await leavePage(drawn, anOwner());
    await act(async () => answer(savedOffer({ status: "DRAFT" })));
    expect(route.push).not.toHaveBeenCalled();
    expect(probe.store?.takeSaved(SCOPE)).toBeNull();
  });
});

describe("no answer (S-75, S-94)", () => {
  it("holds the form, focuses the notice, and Try again sends the same key", async () => {
    offers.createOffer.mockResolvedValueOnce({ status: "offline" });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(
      screen.getByRole("heading", { name: "We couldn't tell whether this was saved." }),
    ).toBeVisible();
    expect(document.activeElement?.className).toBe("offer-unknown");
    expect(screen.getByRole("button", { name: "Save as draft" })).toHaveAttribute(
      "aria-disabled",
      "true",
    );
    await press("Save as draft");
    expect(offers.createOffer).toHaveBeenCalledTimes(1);
    expect(screen.getByLabelText(/^Name \(Required\)/)).toBeDisabled();
    expect(screen.getByRole("button", { name: "Change category" })).toBeDisabled();
    await press("Try again");
    expect(sent(1)).toEqual(sent(0));
    expect(route.push).toHaveBeenCalledWith(LIST);
  });

  it("waits out a 429 before Try again, and says how long", async () => {
    offers.createOffer.mockResolvedValueOnce({ status: "rate-limited", retryAfterSeconds: 30 });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    expect(screen.getByText("Too many changes. Try again in 30 seconds.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Try again" })).toBeDisabled();
  });

  it("leaves with Discard, dropping what it held and leaving no notice", async () => {
    offers.createOffer.mockResolvedValueOnce({ status: "unavailable" });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    await press("Discard");
    expect(route.push).toHaveBeenCalledWith(LIST);
    expect(probe.store?.takeSaved(SCOPE)).toBeNull();
    expect(probe.store?.isUnsaved).toBe(false);
  });

  it("says a 409 on the item after Try again most likely means the first one saved", async () => {
    offers.createOffer.mockResolvedValueOnce({ status: "offline" });
    offers.createOffer.mockResolvedValueOnce({
      status: "invalid",
      fields: [{ field: "catalogItemId", code: "conflict" }],
    });
    await renderNew(anOwner());
    await fillFans();
    await press("Save as draft");
    await press("Try again");
    expect(screen.getByText(/most likely saved the first time/)).toBeVisible();
    expect(screen.getByRole("link", { name: "Go to the list" })).toHaveAttribute("href", LIST);
  });
});
