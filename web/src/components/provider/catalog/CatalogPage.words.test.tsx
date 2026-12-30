import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { BusinessKind } from "@/lib/business-kind";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferOutcome, OfferPage, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aRental, aService, NOW } from "./catalog-fixtures";
import { anOwner, aPage, foundOffer, renderRoute, rowOf, written } from "./catalog-test-kit";
import { signedIn, standInForDialogs } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";

// BUG-054, DEC-112: a branch's list in the words of its business, and each row in its category's.

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog",
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({
  readOffers: vi.fn<() => Promise<OfferOutcome<OfferPage>>>(),
  readOffer: vi.fn<() => Promise<OfferOutcome<ProviderOffer>>>(),
  confirmOffer: vi.fn<() => Promise<OfferOutcome<Written>>>(),
  changeOfferStatus: vi.fn<() => Promise<OfferOutcome<ProviderOffer>>>(),
  deleteOffer: vi.fn<() => Promise<OfferOutcome<null>>>(),
}));
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  ...api,
}));
const taxonomy = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => taxonomy);

let restoreDialogs: () => void;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  restoreDialogs = standInForDialogs();
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  for (const mock of Object.values(api)) mock.mockReset();
  api.readOffers.mockResolvedValue(aPage([aRental()]));
  categoryIs("general");
});

afterEach(() => {
  cleanup();
  restoreDialogs();
  vi.useRealTimers();
});

const categoryIs = (kind: BusinessKind, takesOffers = true) =>
  taxonomy.readCategoryFacts
    .mockReset()
    .mockResolvedValue({ status: "found", name: "Its category", takesOffers, kind });

/** The list of a business that is all `kind`. */
const show = (kind: BusinessKind, business: ProviderBusiness = anOwner()) =>
  renderRoute(business, { kind, isStay: kind === "stay" });

const heading = () => screen.getByRole("heading", { level: 1 }).textContent;
const columns = () => screen.getAllByRole("columnheader").map((column) => column.textContent);
const press = (name: string) =>
  act(async () => fireEvent.click(rowOf("Honda Activa").getByRole("button", { name })));

describe("the list in the words of its business", () => {
  it.each([
    {
      kind: "general",
      title: "Products and services",
      add: "Add a product or service",
      column: "Stock or service details",
      search: "Search by name, brand, model or SKU",
      empty: "No products or services here yet.",
      first: "Add your first product or service",
    },
    {
      kind: "service",
      title: "Services",
      add: "Add a service",
      column: "Service details",
      search: "Search by name or your own code",
      empty: "No services here yet.",
      first: "Add your first service",
    },
    {
      kind: "rental",
      title: "Items for rent",
      add: "Add an item for rent",
      column: "Availability and details",
      search: "Search by name, brand, model or your own code",
      empty: "No items for rent here yet.",
      first: "Add your first item for rent",
    },
    {
      kind: "stay",
      title: "Rooms",
      add: "Add a room type",
      column: "Availability and details",
      search: "Search by name or your own code",
      empty: "No rooms here yet.",
      first: "Add your first room type",
    },
  ] as const)("speaks of $title", async ({ kind, ...words }) => {
    await show(kind);

    expect(heading()).toBe(`${words.title}: Jayanagar`);
    expect(document.title).toMatch(new RegExp(`^${words.title} – `));
    expect(screen.getByRole("table", { name: `${words.title}, newest first` })).toBeVisible();
    expect(screen.getByRole("link", { name: words.add })).toBeVisible();
    expect(columns()).toContain(words.column);
    // The narrow screens' cards name the cell as the table's column does.
    expect(document.querySelector(`td[data-label="${words.column}"]`)).not.toBeNull();
    expect(screen.getByLabelText(words.search)).toBeInTheDocument();
    cleanup();

    api.readOffers.mockResolvedValue(aPage([]));
    await show(kind);
    expect(screen.getByText(words.empty)).toBeVisible();
    expect(screen.getByRole("link", { name: words.first })).toBeVisible();
  });

  it("speaks of prices and details, not stock, to an unverified business", async () => {
    await show("stay", anOwner({ verificationStatus: "PENDING" }));

    expect(
      screen.getByText(
        "Until your business is verified, you can only pause or delete these, and customers see " +
          "their prices and details as not recently confirmed.",
      ),
    ).toBeVisible();
  });

  it("asks what needs confirming in its own words", async () => {
    await show("rental");

    const option = (name: string) => screen.queryByRole("option", { name });
    expect(option("Rental details need confirming")).toBeInTheDocument();
    expect(option("Service details need confirming")).toBeNull();
  });

  it.each(["service", "rental", "stay"] as const)(
    "offers a business that is all %s no filter by stock, which it has none of (BUG-087)",
    async (kind) => {
      await show(kind);

      expect(screen.queryByLabelText("Stock")).toBeNull();
      expect(screen.queryByRole("option", { name: "Stock needs confirming" })).toBeNull();
      expect(screen.getByRole("option", { name: "Price needs confirming" })).toBeInTheDocument();
    },
  );

  it("offers any other business the filters by stock", async () => {
    await show("general");

    expect(screen.getByLabelText("Stock")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Stock needs confirming" })).toBeInTheDocument();
  });
});

describe("a row in the words of its category", () => {
  it.each([
    ["rental", "For rent", "Rental details", "Tell customers whether they can rent it now."],
    ["stay", "Room", "Room details", "Tell customers whether you have a place free in it now."],
  ] as const)(
    "speaks of a %s, whatever else the business does",
    async (kind, tag, details, ask) => {
      categoryIs(kind);
      const unsaid = { state: "NOT_CONFIRMED", confirmedAt: null, currentUntil: null } as const;
      api.readOffers.mockResolvedValue(aPage([aRental(unsaid)]));
      await show("general");

      const row = rowOf("Honda Activa");
      expect(row.getByText(details)).toBeVisible();
      expect(row.getByText(ask)).toBeVisible();
      expect(row.getByRole("rowheader")).toHaveTextContent(new RegExp(`${tag} · Its category`));
    },
  );

  it("says in the business's words what its category no longer says", async () => {
    taxonomy.readCategoryFacts.mockResolvedValue({ status: "gone" });
    api.readOffers.mockResolvedValue(aPage([aService({ title: "Double sharing room" })]));
    await show("stay");

    expect(rowOf("Double sharing room").getByText("Room details")).toBeVisible();
  });

  it("says why it can't be published, of what the category takes", async () => {
    categoryIs("rental", false);
    api.readOffers.mockResolvedValue(aPage([aRental({}, { status: "PAUSED" })]));
    await show("general");

    expect(
      rowOf("Honda Activa").getByText(
        "Its category no longer takes items for rent, so it can't be published.",
      ),
    ).toBeVisible();
  });

  it("says what was confirmed, and a blocked publish's check", async () => {
    categoryIs("rental");
    const old = { confirmedAt: "2026-06-01T08:00:00Z", freshness: "STALE" };
    const draft = aRental({}, { status: "PAUSED", serviceDetails: old });
    api.readOffers.mockResolvedValue(aPage([draft]));
    api.confirmOffer.mockResolvedValue(written({ ...draft, version: 6 }));
    api.readOffer.mockResolvedValue(foundOffer({ ...draft, version: 6 }));
    api.changeOfferStatus.mockResolvedValue({
      status: "blocked",
      fields: [{ field: "categoryId", code: "category_not_available" }],
    });
    await show("general");

    await press("Details still correct");
    expect(document.querySelector(".catalog-status")?.textContent).toBe(
      "Rental details confirmed for Honda Activa.",
    );
    await press("Publish");
    expect(
      rowOf("Honda Activa").getByText("Its category doesn't take items for rent now."),
    ).toBeVisible();
  });
});
