import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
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
import {
  aDraftCreator,
  anEditor,
  anOwner,
  aPage,
  fans,
  foundOffer,
  later,
  renderRoute,
  rowOf,
  rowTitle,
  written,
} from "./catalog-test-kit";
import { click, PERSON, signedIn, standInForDialogs } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";

// ST-053 slice e1, SCR-WP-09's row actions (design §38.2 item 6, §38.10; AC-e5, AC-e6; D-E4,
// D-E6, D-E8, D-E10, D-E12; UX E-UX5; security S-75, S-77, S-78, S-81).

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
const freshPrice = {
  ...anOffer().price,
  confirmedAt: new Date(NOW).toISOString(),
  freshness: "FRESH",
};
const confirmedFan = anOffer({ version: 6, price: freshPrice });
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

describe("Price still correct (AC-e5, S-75)", () => {
  it("confirms the price at the version shown, and says it was confirmed just now", async () => {
    api.confirmOffer.mockResolvedValue(written(confirmedFan));
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(api.confirmOffer).toHaveBeenCalledWith(
      { id: "offer-1", version: 5 },
      { fields: ["PRICE"] },
      expect.stringMatching(/^key-/),
      PERSON,
    );
    expect(rowOf("Ceiling fan").getByText(/^Confirmed just now/)).toBeVisible();
    expect(rowOf("Ceiling fan").queryByRole("button", { name: "Price still correct" })).toBeNull();
    expect(status()).toHaveTextContent("Price confirmed for Ceiling fan.");
    expect(document.activeElement).toBe(screen.getByRole("rowheader", { name: /Ceiling fan/ }));
  });

  it("offers no Price still correct for a FRESH price", async () => {
    api.readOffers.mockResolvedValue(aPage([confirmedFan]));
    await renderRoute(anOwner());
    expect(screen.queryByRole("button", { name: "Price still correct" })).toBeNull();
  });

  it("keeps a lost answer's key and version for Try again; a new press, a new key", async () => {
    api.confirmOffer.mockResolvedValueOnce({ status: "offline" });
    await renderRoute(anOwner());
    await click("Price still correct");
    const [firstAt, firstBody, firstKey] = api.confirmOffer.mock.calls[0];
    expect(screen.getByText("Couldn't save – try again.")).toBeVisible();
    expect(document.activeElement?.textContent).toMatch(/Couldn't save/);
    api.confirmOffer.mockResolvedValueOnce({ status: "unavailable" });
    await click("Try again");
    expect(api.confirmOffer.mock.calls[1]).toEqual([firstAt, firstBody, firstKey, PERSON]);
    api.confirmOffer.mockResolvedValueOnce(written(confirmedFan));
    await click("Price still correct");
    expect(api.confirmOffer.mock.calls[2][2]).not.toBe(firstKey);
    expect(screen.queryByText("Couldn't save – try again.")).toBeNull();
  });

  it("drops Try again once the row is read at a new version (S-75)", async () => {
    api.confirmOffer.mockResolvedValueOnce({ status: "offline" });
    await renderRoute(anOwner());
    await click("Price still correct");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer({ version: 7 }), aService()]));
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
  });

  it("reads the offer again after a replayed answer, which may be older (D-E4)", async () => {
    api.confirmOffer.mockResolvedValue(written(anOffer(), true));
    api.readOffer.mockResolvedValue(foundOffer(confirmedFan));
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(api.readOffer).toHaveBeenCalledWith("offer-1", PERSON);
    expect(rowOf("Ceiling fan").getByText(/^Confirmed just now/)).toBeVisible();
    expect(status()).toHaveTextContent("Price confirmed for Ceiling fan.");
  });

  it("still says done after a replay whose re-read failed", async () => {
    api.confirmOffer.mockResolvedValue(written(anOffer(), true));
    api.readOffer.mockResolvedValue({ status: "offline" });
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(status()).toHaveTextContent("Price confirmed for Ceiling fan.");
  });

  it("reads the offer again after a 412 and says someone else changed it (D-E10)", async () => {
    api.confirmOffer.mockResolvedValue({ status: "conflict" });
    api.readOffer.mockResolvedValue(foundOffer(anOffer({ version: 9, title: "Fan, white" })));
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(rowTitle("Fan, white")).toBeVisible();
    const notice = screen.getByText(/Someone else changed this/);
    expect(document.activeElement).toBe(notice.parentElement);
    expect(status()).toHaveTextContent("");
  });

  it("removes a row the API no longer finds, and focuses the list's title", async () => {
    api.confirmOffer.mockResolvedValue({ status: "not-found" });
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(rowTitle("Ceiling fan")).toBeNull();
    expect(status()).toHaveTextContent("That item is no longer here.");
    expect(document.activeElement).toBe(screen.getByRole("heading", { level: 1 }));
  });

  it("removes a row whose re-read after a refusal is not found", async () => {
    api.confirmOffer.mockResolvedValue({ status: "refused", code: "idempotency_key_reused" });
    api.readOffer.mockResolvedValue({ status: "not-found" });
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(rowTitle("Ceiling fan")).toBeNull();
  });

  it.each([
    [{ status: "refused" as const, code: "business_unmanaged" }, "Your business must be verified"],
    [{ status: "refused" as const, code: "idempotency_key_reused" }, "This couldn't be saved."],
    [{ status: "too-large" as const }, "This couldn't be saved."],
  ])("says %o in the row's words, never as saved", async (refusal, words) => {
    api.confirmOffer.mockResolvedValue(refusal);
    api.readOffer.mockResolvedValue(foundOffer(anOffer()));
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(rowOf("Ceiling fan").getByText(new RegExp(words))).toBeVisible();
    expect(status()).toHaveTextContent("");
  });

  it("says when to try again after too many changes, and how long when told", async () => {
    api.confirmOffer.mockResolvedValueOnce({ status: "rate-limited", retryAfterSeconds: 30 });
    api.confirmOffer.mockResolvedValueOnce({ status: "rate-limited", retryAfterSeconds: null });
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(screen.getByText("Too many changes. Try again in 30 seconds.")).toBeVisible();
    await click("Try again");
    expect(screen.getByText("Too many changes. Try again later.")).toBeVisible();
  });

  it("asks a signed-out person to sign in, and reads nothing again", async () => {
    api.confirmOffer.mockResolvedValue({ status: "signed-out" });
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
    expect(api.readOffer).not.toHaveBeenCalled();
  });

  it("sends one write at a time, and drops an answer after the page went", async () => {
    const answer = later<OfferOutcome<Written>>();
    api.confirmOffer.mockReturnValue(answer.promise);
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(screen.getByRole("button", { name: "Price still correct" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Price still correct" })).toHaveAttribute(
      "aria-busy",
      "true",
    );
    expect(screen.getByRole("button", { name: "Details still correct" })).toBeDisabled();
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(api.readOffers).toHaveBeenCalledTimes(1);
    cleanup();
    await act(async () => answer.settle(written(confirmedFan)));
    expect(api.readOffer).not.toHaveBeenCalled();
  });
});

describe("answers that come after the list moved on (D-E10)", () => {
  it("doesn't bring back a row a re-read no longer holds", async () => {
    const reread = later<OfferOutcome<OfferPage>>();
    const answer = later<OfferOutcome<Written>>();
    await renderRoute(anOwner());
    api.readOffers.mockReturnValueOnce(reread.promise);
    await act(async () => window.dispatchEvent(new Event("focus")));
    api.confirmOffer.mockReturnValue(answer.promise);
    await click("Price still correct");
    await act(async () => reread.settle(aPage([aService()])));
    await act(async () => answer.settle(written(confirmedFan)));
    expect(rowTitle("Ceiling fan")).toBeNull();
  });

  it("leaves another filter's rows alone when an answer comes after the change", async () => {
    const answer = later<OfferOutcome<Written>>();
    await renderRoute(anOwner());
    api.confirmOffer.mockReturnValue(answer.promise);
    await click("Price still correct");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()]));
    fireEvent.change(screen.getByLabelText("Search by name, brand, model or SKU"), {
      target: { value: "fan" },
    });
    await click("Search");
    await act(async () => answer.settle(written(confirmedFan)));
    expect(rowOf("Ceiling fan").getByText(/Confirmed 10 days ago/)).toBeVisible();
  });
});

describe("Details still correct and Save stock (AC-e6)", () => {
  it("confirms a service's details", async () => {
    api.confirmOffer.mockResolvedValue(
      written(aService({ version: 6, serviceDetails: { confirmedAt: null, freshness: "FRESH" } })),
    );
    await renderRoute(anOwner());
    await click("Details still correct");
    expect(api.confirmOffer.mock.calls[0][1]).toEqual({ fields: ["SERVICE_DETAILS"] });
    expect(status()).toHaveTextContent("Service details confirmed for Blouse stitching.");
  });

  it("saves the stock chosen only on Save stock, and leaves the price stamp alone", async () => {
    const saved = anOffer({ version: 6, stock: { ...anOffer().stock!, status: "LOW_STOCK" } });
    api.confirmOffer.mockResolvedValue(written(saved));
    await renderRoute(anOwner());
    fireEvent.change(screen.getByLabelText("Stock for Ceiling fan"), {
      target: { value: "LOW_STOCK" },
    });
    expect(api.confirmOffer).not.toHaveBeenCalled();
    await click("Save stock");
    expect(api.confirmOffer.mock.calls[0][1]).toEqual({
      fields: ["STOCK"],
      stockStatus: "LOW_STOCK",
    });
    expect(rowOf("Ceiling fan").getByText("Low stock", { selector: "span" })).toBeVisible();
    expect(rowOf("Ceiling fan").getByText(/Confirmed 10 days ago/)).toBeVisible();
    expect(status()).toHaveTextContent("Stock saved for Ceiling fan.");
  });

  it("shows no stock for a product whose category doesn't track it", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ stock: null })]));
    await renderRoute(anOwner());
    expect(screen.queryByRole("button", { name: "Save stock" })).toBeNull();
    expect(screen.queryByText("In stock", { selector: "span" })).toBeNull();
  });

  // BUG-020: PublishChecks refuses only a draft's creator; a catalog editor publishes.
  it("offers a catalog editor the stock, the price and Publish (S-77, BUG-020)", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ status: "DRAFT" })]));
    await renderRoute(anEditor());
    expect(screen.getByRole("button", { name: "Save stock" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Publish" })).toBeInTheDocument();
    expect(screen.queryByText(/ownership is verified/)).toBeNull();
  });

  // BUG-021: OfferAccess lets a draft's creator confirm on its own, unverified business.
  it("offers a draft's creator the confirms and says its offers stay drafts", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ status: "DRAFT" })]));
    await renderRoute(aDraftCreator());
    expect(screen.getByRole("button", { name: "Save stock" })).toBeVisible();
    expect(screen.getByRole("button", { name: /Price still correct/ })).toBeVisible();
    expect(screen.getByText(/what you add here stays a draft/)).toBeVisible();
    expect(screen.getByText(/Drafts can be published once/)).toBeVisible();
    expect(screen.queryByRole("button", { name: "Publish" })).toBeNull();
  });
});
