import { cleanup, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type {
  ConfirmBody,
  OfferFilter,
  OfferOutcome,
  OfferPage,
  ProviderOffer,
  Written,
} from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { anOffer, aService, NOW } from "./catalog-fixtures";
import { anOwner, aPage, fans, foundOffer, renderRoute, rowOf, rowTitle } from "./catalog-test-kit";
import { click, PERSON, signedIn, standInForDialogs } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";

// ST-053 slice e1, SCR-WP-09's publish, pause and delete, and what each row offers (design
// §38.2 item 6, §38.10; D-E6, D-E8, D-E10, D-E12; UX E-UX5; security S-77, S-78, S-81).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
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
type At = { id: string; version: number };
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
  readOffer: vi.fn<(id: string, guard: CallGuard) => Promise<OfferOutcome<ProviderOffer>>>(),
  confirmOffer:
    vi.fn<
      (at: At, body: ConfirmBody, key: string, guard: CallGuard) => Promise<OfferOutcome<Written>>
    >(),
  changeOfferStatus:
    vi.fn<
      (
        at: At,
        change: "publish" | "pause",
        guard: CallGuard,
      ) => Promise<OfferOutcome<ProviderOffer>>
    >(),
  deleteOffer: vi.fn<(at: At, guard: CallGuard) => Promise<OfferOutcome<null>>>(),
}));
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  ...api,
}));
const taxonomy = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => taxonomy);
vi.mock("@/lib/random-id", () => {
  let count = 0;
  return { randomId: () => `key-${(count += 1)}` };
});

/** The list's own status line (the editor's notice has its own region above it). */
const status = () => document.querySelector<HTMLElement>(".catalog-status")!;
let restoreDialogs: () => void;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  restoreDialogs = standInForDialogs();
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readOffers.mockReset().mockResolvedValue(aPage([anOffer(), aService()]));
  api.readOffer.mockReset();
  api.confirmOffer.mockReset();
  api.changeOfferStatus.mockReset();
  api.deleteOffer.mockReset();
  taxonomy.readCategoryFacts.mockReset().mockResolvedValue(fans);
});

afterEach(() => {
  cleanup();
  restoreDialogs();
  vi.useRealTimers();
});

describe("publish, pause and delete (D-E10, D-E12, E-UX5)", () => {
  it("publishes a draft from More, and says so", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ status: "DRAFT" })]));
    api.changeOfferStatus.mockResolvedValue(foundOffer(anOffer({ version: 6 })));
    await renderRoute(anOwner());
    expect(screen.getByText(/^More for/).closest("details")).not.toHaveAttribute("open");
    await click("Publish");
    expect(api.changeOfferStatus).toHaveBeenCalledWith(
      { id: "offer-1", version: 5 },
      "publish",
      PERSON,
    );
    expect(rowOf("Ceiling fan").getByText("Published")).toBeVisible();
    expect(status()).toHaveTextContent("Ceiling fan is published.");
  });

  it("lists a blocked publish's checks in words (D-E12)", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ status: "DRAFT" })]));
    api.changeOfferStatus.mockResolvedValue({
      status: "blocked",
      fields: [
        { field: "stockStatus", code: "stock_missing" },
        { field: "price", code: "price_not_recently_confirmed" },
      ],
    });
    api.readOffer.mockResolvedValue(foundOffer(anOffer({ status: "DRAFT" })));
    await renderRoute(anOwner());
    await click("Publish");
    const row = rowOf("Ceiling fan");
    expect(row.getByText("This can't be published yet:")).toBeVisible();
    expect(row.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Say whether it's in stock.",
      "Confirm its price is still correct first.",
    ]);
  });

  it("counts a pause whose answer was lost and whose re-read shows it paused as done", async () => {
    api.changeOfferStatus.mockResolvedValue({ status: "conflict" });
    api.readOffer.mockResolvedValue(foundOffer(anOffer({ status: "PAUSED", version: 6 })));
    await renderRoute(anOwner());
    await click("Pause", rowOf("Ceiling fan").getByRole("group"));
    expect(api.changeOfferStatus).toHaveBeenCalledWith(
      { id: "offer-1", version: 5 },
      "pause",
      PERSON,
    );
    expect(status()).toHaveTextContent("Ceiling fan is paused.");
    expect(screen.queryByText(/Someone else changed this/)).toBeNull();
  });

  it("asks before deleting, Keep it first, and keeps the row on Keep it", async () => {
    await renderRoute(anOwner());
    await click("Delete", rowOf("Ceiling fan").getByRole("group"));
    const dialog = screen.getByRole("dialog", { name: "Delete Ceiling fan?" });
    expect(dialog).toHaveTextContent("This can't be undone");
    expect(document.activeElement).toHaveTextContent("Keep it as it is");
    await click("Keep it as it is");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(api.deleteOffer).not.toHaveBeenCalled();
  });

  it.each([
    ["deleted", { status: "found" as const, value: null }],
    ["answered 404 after a lost answer", { status: "not-found" as const }],
  ])("removes a row %s and says it was deleted", async (_, outcome) => {
    api.deleteOffer.mockResolvedValue(outcome);
    await renderRoute(anOwner());
    await click("Delete", rowOf("Ceiling fan").getByRole("group"));
    await click("Delete for good");
    expect(api.deleteOffer).toHaveBeenCalledWith({ id: "offer-1", version: 5 }, PERSON);
    expect(rowTitle("Ceiling fan")).toBeNull();
    expect(status()).toHaveTextContent("Ceiling fan was deleted.");
    expect(document.activeElement).toBe(screen.getByRole("heading", { level: 1 }));
  });

  it("keeps the row and offers Try again after a delete with no answer", async () => {
    api.deleteOffer.mockResolvedValue({ status: "offline" });
    await renderRoute(anOwner());
    await click("Delete", rowOf("Ceiling fan").getByRole("group"));
    await click("Delete for good");
    expect(rowOf("Ceiling fan").getByText("Couldn't save – try again.")).toBeVisible();
    api.deleteOffer.mockResolvedValue({ status: "not-found" });
    await click("Try again");
    expect(api.deleteOffer).toHaveBeenLastCalledWith({ id: "offer-1", version: 5 }, PERSON);
    expect(rowTitle("Ceiling fan")).toBeNull();
  });
});

describe("what a row offers (D-E6, D-E8, S-77)", () => {
  it("offers a SUSPENDED offer nothing and says why", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ status: "SUSPENDED" })]));
    await renderRoute(anOwner());
    expect(screen.getByText(/Suspended by our team/)).toBeVisible();
    expect(screen.queryByText("More for Ceiling fan")).toBeNull();
    expect(screen.queryByRole("button")?.textContent ?? "").not.toMatch(/still correct|stock/);
  });

  it("says how an ended offer shows again", async () => {
    const ended = { ...anOffer().price, freshness: "EXPIRED" };
    api.readOffers.mockResolvedValue(
      aPage([anOffer({ status: "EXPIRED", price: ended, validUntil: "2026-12-01T18:29:59Z" })]),
    );
    await renderRoute(anOwner());
    expect(screen.getByText(/This has ended/)).toBeVisible();
    expect(screen.getByText(/Ended on 1 Dec 2026/)).toBeVisible();
  });

  it("offers an offer in a category that takes none only confirm, pause and delete", async () => {
    taxonomy.readCategoryFacts.mockResolvedValue({
      status: "found",
      name: "Pets",
      takesOffers: false,
      kind: "general",
    });
    api.readOffers.mockResolvedValue(aPage([anOffer({ status: "PAUSED" })]));
    await renderRoute(anOwner());
    expect(screen.getByText(/Its category no longer takes products/)).toBeVisible();
    expect(screen.queryByRole("button", { name: "Publish" })).toBeNull();
    expect(screen.getByRole("button", { name: "Delete" })).toBeInTheDocument();
  });

  it("offers an unmanaged business pause and delete only", async () => {
    await renderRoute(anOwner({ managementStatus: "UNMANAGED" }));
    expect(screen.queryByRole("button", { name: "Price still correct" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Save stock" })).toBeNull();
    expect(screen.getAllByRole("button", { name: "Pause" })).toHaveLength(2);
  });

  it("offers a role it doesn't know the list only, read only", async () => {
    await renderRoute(anOwner({ roles: ["VIEWER"] }));
    expect(rowTitle("Ceiling fan")).toBeVisible();
    expect(screen.queryByText("More for Ceiling fan")).toBeNull();
    expect(screen.queryByRole("button", { name: "Save stock" })).toBeNull();
  });
});

// ST-081 slice 3 (J04): the list shows; nothing on it can be changed.
it("offers no change to a suspended branch's offers, and says why", async () => {
  list.readBusinessBranches.mockResolvedValue({
    status: "found",
    value: [aBranch({ status: "SUSPENDED" })],
  });
  await renderRoute(anOwner());
  expect(screen.getByRole("note")).toHaveTextContent(`${BRAND_NAME} has suspended this branch.`);
  expect(rowTitle("Ceiling fan")).toBeVisible();
  expect(screen.queryByRole("link", { name: /Add a product/ })).toBeNull();
  expect(
    screen.queryByRole("button", { name: /Delete|Pause|Publish|Still|Save stock/ }),
  ).toBeNull();
  expect(screen.getByRole("button", { name: /Search|Apply|Show/ })).toBeEnabled();
});
