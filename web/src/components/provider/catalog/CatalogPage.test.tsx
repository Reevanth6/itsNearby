import { act, cleanup, fireEvent, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferFilter, OfferOutcome, OfferPage } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { anOffer, aService, NOW } from "./catalog-fixtures";
import {
  anEditor,
  aDraftCreator,
  anOwner,
  aPage,
  fans,
  later,
  renderRoute,
  rowOf,
  rowTitle,
} from "./catalog-test-kit";
import { click, PERSON, signedIn } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";

// ST-053 slice e1, SCR-WP-09's gate, list and filters (design §38.2, §38.10; AC-e4; D-E7, D-E8,
// D-E10, D-E11; UX E-UX3, E-UX4, E-UX10, E-UX14, E-UX15; security S-76, S-77, S-78, S-81, S-84).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({
  query: "",
  replace: vi.fn<(href: string, options?: unknown) => void>(),
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog",
  useRouter: () => ({ push: vi.fn(), replace: route.replace }),
  useSearchParams: () => new URLSearchParams(route.query),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({
  readOffers:
    vi.fn<
      (
        branchId: string,
        filter: OfferFilter,
        cursor: string | null,
        guard: CallGuard,
      ) => Promise<OfferOutcome<OfferPage>>
    >(),
}));
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  ...api,
}));
const taxonomy = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => taxonomy);

const NO_FILTER: OfferFilter = {
  status: null,
  freshness: null,
  categoryId: null,
  stockStatus: null,
  q: null,
};

/** The price line as one text: the unit is in its own <bdi> inside it. */
const priceLine = (text: string) => (_: string, element: Element | null) =>
  element?.tagName === "STRONG" && element.textContent === text;

beforeEach(() => {
  // The page's clock is the fixtures' (only Date: the page's timers stay real).
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  auth.session = signedIn();
  route.query = "";
  route.replace.mockReset();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readOffers.mockReset().mockResolvedValue(aPage([anOffer(), aService()]));
  taxonomy.readCategoryFacts.mockReset().mockResolvedValue(fans);
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

describe("the catalog's gate (D-E7, S-57, S-77)", () => {
  it("waits for 40.6b's list, then reads the branch's offers for this person", async () => {
    list.readBusinessBranches.mockReturnValue(new Promise(() => {}));
    await renderRoute(anOwner());
    expect(document.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(api.readOffers).not.toHaveBeenCalled();
  });

  it("says a branch the list doesn't hold is not found, and reads no offers", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ id: "b2" })],
    });
    await renderRoute(anOwner());
    expect(screen.getByRole("alert")).toHaveTextContent("you don't have access");
    expect(api.readOffers).not.toHaveBeenCalled();
  });

  it("says a list it couldn't read, and reads it again on Try again", async () => {
    list.readBusinessBranches.mockResolvedValue({ status: "unavailable" });
    await renderRoute(anOwner());
    list.readBusinessBranches.mockResolvedValue({ status: "found", value: [aBranch()] });
    await click("Try again");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Products and services: Jayanagar",
    );
  });

  it("says the offers' own 404 is not found (S-81)", async () => {
    api.readOffers.mockResolvedValue({ status: "not-found" });
    await renderRoute(anOwner());
    expect(screen.getByRole("alert")).toHaveTextContent("you don't have access");
  });

  it("reads the offers with the first page's filter and this person's guard", async () => {
    await renderRoute(anOwner());
    expect(api.readOffers).toHaveBeenCalledWith("branch-1", NO_FILTER, null, PERSON);
  });

  it("takes an owner back to the branch, a catalog editor to the branches (S-77)", async () => {
    await renderRoute(anOwner());
    expect(screen.getByRole("link", { name: "Back to \u2068Jayanagar\u2069" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1",
    );
    cleanup();
    await renderRoute(anEditor());
    expect(screen.getByRole("link", { name: "Back to branches" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches",
    );
  });
});

describe("the rows (AC-e4, E-UX4, S-76, S-84)", () => {
  it("shows each row's price as customers read it, its stock, freshness and status", async () => {
    await renderRoute(anOwner());
    const fan = rowOf("Ceiling fan");
    expect(fan.getByText("₹2,499")).toBeVisible();
    expect(fan.getByText(/Confirmed 10 days ago – check it's still right/)).toBeVisible();
    expect(fan.getByText("In stock", { selector: "span" })).toBeVisible();
    expect(fan.getByText(/^Confirmed yesterday \(/)).toBeVisible();
    expect(fan.getByText("Published")).toBeVisible();
    const tailoring = rowOf("Blouse stitching");
    expect(tailoring.getByText(priceLine("Starting at ₹450 / piece"))).toBeVisible();
    expect(tailoring.getByText("Service details")).toBeVisible();
    expect(
      tailoring.getByText(/Not recently confirmed – customers see it marked so too/),
    ).toBeVisible();
  });

  it("notes a product's MRP under its price", async () => {
    api.readOffers.mockResolvedValue(
      aPage([anOffer({ price: { ...anOffer().price, mrp: 2999 } })]),
    );
    await renderRoute(anOwner());
    expect(rowOf("Ceiling fan").getByText("MRP ₹2,999")).toBeVisible();
  });

  it("shows no number for a price on request (AC-e4)", async () => {
    const quote = { ...anOffer().price, type: "QUOTE" as const, amount: null };
    api.readOffers.mockResolvedValue(aPage([anOffer({ price: quote })]));
    await renderRoute(anOwner());
    const row = rowOf("Ceiling fan");
    expect(row.getByText("Price on enquiry")).toBeVisible();
    expect(row.queryByText(/₹/)).toBeNull();
  });

  it("isolates each provider text in its own <bdi>, the price outside (S-76, S-84)", async () => {
    const price = { ...anOffer().price, unit: "\u202Ehtnom" };
    api.readOffers.mockResolvedValue(
      aPage([anOffer({ titleOverride: "\u202Enaf", brand: "אבג", model: "M1", price })]),
    );
    await renderRoute(anOwner());
    const header = screen.getByRole("rowheader");
    const isolated = [...header.closest("tr")!.querySelectorAll("bdi")].map(
      (bdi) => bdi.textContent,
    );
    // The title, brand, model, category and unit; then the title in the stock label and in
    // More's summary, each in its own <bdi> rather than joined into the sentence (S-87).
    expect(isolated).toEqual([
      "\u202Enaf",
      "אבג",
      "M1",
      "Fans",
      "\u202Ehtnom",
      "\u202Enaf",
      "\u202Enaf",
    ]);
    expect(
      screen.getByText("₹2,499", { exact: false }).closest("strong")?.firstChild?.nodeName,
    ).toBe("#text");
  });

  it("names each category once, and one no longer available (D-E8)", async () => {
    taxonomy.readCategoryFacts.mockImplementation((id) =>
      Promise.resolve(id === "category-2" ? { status: "gone" } : fans),
    );
    api.readOffers.mockResolvedValue(
      aPage([anOffer(), aService({ categoryId: "category-2" }), anOffer({ id: "offer-3" })]),
    );
    await renderRoute(anOwner());
    expect(taxonomy.readCategoryFacts).toHaveBeenCalledTimes(2);
    expect(taxonomy.readCategoryFacts).toHaveBeenCalledWith("category-1", "en");
    expect(rowOf("Blouse stitching").getByText("Category no longer available")).toBeVisible();
  });

  it("shows a table with its caption, cards under 600 px by the same markup (E-UX14)", async () => {
    await renderRoute(anOwner());
    const table = screen.getByRole("table", { name: "Products and services, newest first" });
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((cell) => cell.textContent),
    ).toEqual(["Item", "Price", "Stock or service details", "Status"]);
    expect(within(table).getAllByRole("cell")[0]).toHaveAttribute("data-label", "Price");
  });
});

describe("the banners (E-UX3, D-E6)", () => {
  it("says customers can't see a branch that isn't published", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ status: "DRAFT" })],
    });
    await renderRoute(anOwner());
    expect(screen.getByText(/Customers can't see this branch yet/)).toBeVisible();
  });

  it("says customers can't see a business that isn't published", async () => {
    await renderRoute(anOwner({ publicationStatus: "DRAFT" }));
    expect(screen.getByText(/Customers can't see this branch yet/)).toBeVisible();
  });

  it("says nothing of the kind for a public branch of a managed business", async () => {
    await renderRoute(anOwner());
    expect(screen.queryByText(/Customers can't see this branch yet/)).toBeNull();
    expect(screen.queryByText(/Until your business is verified/)).toBeNull();
  });

  it("says a business not verified yet only pauses or deletes", async () => {
    await renderRoute(anOwner({ verificationStatus: "PENDING" }));
    expect(screen.getByText(/^Until your business is verified/)).toBeVisible();
    expect(screen.queryByText(/managed by its owner/)).toBeNull();
  });

  it("says an unmanaged business only pauses or deletes; no reconfirm filter", async () => {
    await renderRoute(anOwner({ managementStatus: "UNMANAGED" }));
    expect(screen.getByText(/^Your business isn't managed by its owner/)).toBeVisible();
    expect(screen.queryByText(/Until your business is verified/)).toBeNull();
    expect(screen.queryByLabelText("Needs confirming")).toBeNull();
    expect(screen.getByLabelText("Status")).toBeInTheDocument();
  });

  // Architect hook review of BUG-021, MINOR 1: a draft's creator confirms, but every price of its
  // unverified business reads STALE, so the filter would list every row.
  it("offers a draft's creator no reconfirm filter", async () => {
    await renderRoute(aDraftCreator());
    expect(screen.getByText(/what you add here stays a draft/)).toBeVisible();
    expect(screen.queryByLabelText("Needs confirming")).toBeNull();
  });
});

describe("the filters (D-E11, E-UX10, E-UX15, S-78, S-81)", () => {
  it("reads the URL's filters, dropping another business's category (S-81)", async () => {
    route.query = "status=PAUSED&needs=STALE_PRICE&category=category-9&stock=LOW_STOCK";
    await renderRoute(anOwner());
    expect(api.readOffers).toHaveBeenCalledWith(
      "branch-1",
      { ...NO_FILTER, status: "PAUSED", freshness: "STALE_PRICE", stockStatus: "LOW_STOCK" },
      null,
      PERSON,
    );
    expect(screen.getByText("Filters").closest("details")).toHaveAttribute("open");
  });

  it("applies the filters by Search: the selects in the URL, the search not (S-78)", async () => {
    await renderRoute(anOwner());
    expect(screen.getByText("Filters").closest("details")).not.toHaveAttribute("open");
    fireEvent.change(screen.getByLabelText("Stock"), { target: { value: "OUT_OF_STOCK" } });
    fireEvent.change(screen.getByLabelText("Category"), { target: { value: "category-1" } });
    expect(route.replace).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText("Search by name, brand, model or SKU"), {
      target: { value: "  FAN-1200 " },
    });
    await click("Search");
    expect(route.replace).toHaveBeenCalledWith(
      "/provider/b/business-1/branches/branch-1/catalog?category=category-1&stock=OUT_OF_STOCK",
      { scroll: false },
    );
    expect(api.readOffers).toHaveBeenLastCalledWith(
      "branch-1",
      { ...NO_FILTER, q: "FAN-1200" },
      null,
      PERSON,
    );
  });

  it("names the category choice by its name, and one not read as no longer available", async () => {
    taxonomy.readCategoryFacts.mockResolvedValue({ status: "unavailable" });
    await renderRoute(anOwner());
    const category = screen.getByLabelText("Category");
    expect(
      within(category)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual(["Any", "Category no longer available"]);
  });

  it("names each choice in words", async () => {
    await renderRoute(anOwner());
    expect(
      within(screen.getByLabelText("Needs confirming")).getByRole("option", {
        name: "Stock needs confirming",
      }),
    ).toBeInTheDocument();
    expect(
      within(screen.getByLabelText("Status")).getByRole("option", { name: "Ended" }),
    ).toBeInTheDocument();
  });

  it("drops a blank search and sends none", async () => {
    await renderRoute(anOwner());
    fireEvent.change(screen.getByLabelText("Search by name, brand, model or SKU"), {
      target: { value: "   " },
    });
    fireEvent.change(screen.getByLabelText("Status"), { target: { value: "DRAFT" } });
    fireEvent.change(screen.getByLabelText("Status"), { target: { value: "" } });
    await click("Search");
    expect(route.replace).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1/catalog", {
      scroll: false,
    });
    expect(api.readOffers).toHaveBeenCalledTimes(1);
  });

  it("says nothing matches, and clears the filters", async () => {
    route.query = "status=PAUSED";
    api.readOffers.mockResolvedValue(aPage([]));
    await renderRoute(anOwner());
    expect(screen.getByText("Nothing here matches these filters.")).toBeVisible();
    await click("Clear filters");
    expect(route.replace).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1/catalog", {
      scroll: false,
    });
  });

  it("searches with no text typed: the selects alone", async () => {
    await renderRoute(anOwner());
    fireEvent.change(screen.getByLabelText("Status"), { target: { value: "DRAFT" } });
    await click("Search");
    expect(route.replace).toHaveBeenCalledWith(
      "/provider/b/business-1/branches/branch-1/catalog?status=DRAFT",
      { scroll: false },
    );
  });

  it("says a branch has nothing yet", async () => {
    api.readOffers.mockResolvedValue(aPage([]));
    await renderRoute(anOwner());
    expect(screen.getByText(/^No products or services here yet\./)).toBeVisible();
  });

  it("drops a page for the last filter that comes after the next (D-E11)", async () => {
    const slow = later<OfferOutcome<OfferPage>>();
    api.readOffers.mockReturnValueOnce(slow.promise);
    await renderRoute(anOwner());
    fireEvent.change(screen.getByLabelText("Search by name, brand, model or SKU"), {
      target: { value: "stitching" },
    });
    api.readOffers.mockResolvedValueOnce(aPage([aService()]));
    await click("Search");
    await act(async () => slow.settle(aPage([anOffer()])));
    expect(rowTitle("Ceiling fan")).toBeNull();
    expect(rowTitle("Blouse stitching")).toBeVisible();
  });
});
