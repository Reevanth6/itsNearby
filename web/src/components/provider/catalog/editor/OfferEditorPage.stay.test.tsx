import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aPgCategory } from "./editor-fixtures";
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

/** A branch that shows its area and never its address: where women's rooms go. */
const areaOnly = aBranch({ locationType: "SERVICE_AREA_ONLY" });

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [areaOnly] });
  provider.readBranch.mockReset();
  taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [] });
  taxonomy.getClusters.mockReset().mockResolvedValue({ status: "found", value: [] });
  facts.readCategoryFacts.mockReset().mockResolvedValue({
    status: "found",
    name: "PG, hostels & co-living",
    takesOffers: true,
    kind: "stay",
  });
  detail.readOfferCategory.mockReset().mockResolvedValue({ status: "found", value: aPgCategory() });
  offers.createOffer.mockReset().mockResolvedValue(savedOffer());
});

// ST-114 (DEC-091; design Docs/design/ST-114-pg-listings.md §4): adding a kind of room to a PG.

const click = (label: string | RegExp) =>
  act(async () => fireEvent.click(screen.getByLabelText(label)));
const legends = () =>
  [...document.querySelectorAll(".offer-group > legend")].map((legend) => legend.textContent);
const sent = () => JSON.parse(JSON.stringify(offers.createOffer.mock.calls[0]?.[0])) as unknown;
const name = () => screen.getByLabelText(/^Name \(Required\)/);

async function openRoom() {
  await renderNew(anOwner({ categoryIds: ["category-pg"] }));
  await press("Choose PG, hostels & co-living");
}

describe("adding a room type", () => {
  it("asks for the room, the rent of one person, what it includes and what to bring", async () => {
    await openRoom();

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Add a room type");
    expect(legends().slice(0, 6)).toEqual([
      "Category",
      "Room",
      "Name",
      "Rent for one person",
      "Included in the rent",
      "What the person must bring",
    ]);
    expect(screen.getByText("Add each kind of room once, not every room.")).toBeVisible();
    // No rent by the hour, no driving licence, and no fact drawn twice.
    for (const label of ["Hour", "Driving licence"])
      expect(screen.queryByLabelText(label)).toBeNull();
    for (const label of [/^Food/, /^Wi-Fi/, "Women"])
      expect(screen.getAllByLabelText(label)).toHaveLength(1);
    expect(screen.queryByText(/never its address/)).toBeNull(); // this branch shows none
  });

  it("sends the room as it was said, and nothing that wasn't", async () => {
    await openRoom();
    await click("Double");
    await click("Women");
    await click("Month");
    await type(/^Rent \(₹\)/, "8500");
    await click("Food");
    await click("AC");
    await click("AC");
    await type("Shortest stay (optional)", "1");
    await act(async () =>
      fireEvent.change(screen.getByLabelText("Counted in"), { target: { value: "MONTH" } }),
    );

    await press("Save as draft");

    expect(sent()).toMatchObject({
      newItem: { name: "Double sharing room", nameKn: "ಇಬ್ಬರ ಹಂಚಿಕೆ ಕೋಣೆ" },
      priceAmount: 8500,
      priceUnit: "month",
    });
    expect((sent() as { attributes: object }).attributes).toEqual({
      stay_sharing: "DOUBLE",
      stay_for: "WOMEN",
      stay_food: true,
      rental_min: 1,
      rental_min_period: "MONTH",
    });
  });

  it("names the room by its sharing until the owner types a name", async () => {
    await openRoom();
    await click("Double");
    expect(name()).toHaveValue("Double sharing room");
    await click("Triple");
    expect(name()).toHaveValue("Triple sharing room");

    await type(/^Name \(Required\)/, "Corner room");
    await click("FOUR_OR_MORE");
    expect(name()).toHaveValue("Corner room");
  });

  it("leaves the name of a sharing it has no words for to the owner", async () => {
    const pg = aPgCategory();
    const attributes = pg.attributes.map((attribute) =>
      attribute.key === "stay_sharing"
        ? { ...attribute, choices: [{ value: "DORM", label: "Dormitory" }] }
        : attribute,
    );
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: { ...pg, attributes } });
    await openRoom();
    await click("Dormitory");
    expect(name()).toHaveValue("");
  });

  it("asks who shares and who can stay, and sends nothing without them", async () => {
    await openRoom();
    await type(/^Name \(Required\)/, "Room");
    await click("Month");
    await type(/^Rent \(₹\)/, "8500");

    await press("Save as draft");

    expect(offers.createOffer).not.toHaveBeenCalled();
    expect(screen.getByRole("group", { name: /^Sharing/ })).toHaveTextContent(/Choose/);
    expect(screen.getByRole("group", { name: /^Who can stay/ })).toHaveTextContent(/Choose/);
  });

  it("says, where the address is shown, that women's rooms need another branch", async () => {
    provider.readBusinessBranches.mockResolvedValue({ status: "found", value: [aBranch()] });
    offers.createOffer.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "attributes.stay_for", code: "needs_area_only" }],
    });
    await openRoom();
    expect(screen.getByText(/A women's PG shows only its area, never its address/)).toBeVisible();
    await click("Double");
    await click("Women");
    await click("Month");
    await type(/^Rent \(₹\)/, "8500");

    await press("Save as draft");

    expect(
      screen.getAllByText(/A women's PG never shows its address. Add a branch/).length,
    ).toBeGreaterThan(0);
  });

  it("has no brand or model, and a hint of its own for the name", async () => {
    await openRoom();
    expect(screen.queryByText("What makes it this service")).toBeNull();
    expect(screen.queryByLabelText(/^Brand/)).toBeNull();
    expect(name()).toHaveAccessibleDescription(/e.g. Double sharing room with AC/);
  });

  it("tells a second room of the same name to take another, at the name", async () => {
    offers.createOffer.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "catalogItemId", code: "conflict" }],
    });
    await openRoom();
    await click("Double");
    await click("Men");
    await click("Month");
    await type(/^Rent \(₹\)/, "8500");
    await press("Save as draft");
    fireEvent.click(screen.getByRole("button", { name: /already lists a room with this name/ }));
    expect(name()).toHaveFocus();
  });

  it("asks a service apartment neither, and calls its rent a rent", async () => {
    const pg = aPgCategory();
    const attributes = pg.attributes.filter(
      ({ key }) => key !== "stay_for" && key !== "stay_sharing",
    );
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: { ...pg, attributes } });
    await openRoom();
    expect(legends().slice(0, 5)).toEqual([
      "Category",
      "Name",
      "Rent",
      "Included in the rent",
      "What the person must bring",
    ]);
  });
});
