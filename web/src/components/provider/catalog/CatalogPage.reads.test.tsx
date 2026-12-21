import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferFilter, OfferOutcome, OfferPage } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { anOffer, aService, daysAgo, NOW } from "./catalog-fixtures";
import {
  anEditor,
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

// ST-053 slice e1, SCR-WP-09's Show more, re-reads and names (design §38.10; D-E10, D-E11;
// security S-76, S-84).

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

describe("Show more and re-reads (D-E10, D-E11)", () => {
  it("S-89: draws only the route's branch's rows, on every page it reads (S-81)", async () => {
    const elsewhere = { branchId: "branch-9" };
    api.readOffers.mockResolvedValueOnce(
      aPage([anOffer(), anOffer({ id: "offer-9", title: "Other fan", ...elsewhere })], "c2"),
    );
    api.readOffers.mockResolvedValueOnce(
      aPage([aService(), aService({ id: "offer-8", title: "Other stitching", ...elsewhere })]),
    );
    await renderRoute(anOwner());
    expect(rowTitle("Other fan")).toBeNull();
    await click("Show more");
    expect(screen.getAllByRole("rowheader")).toHaveLength(2);
    expect(rowTitle("Other stitching")).toBeNull();
  });

  it("reads the next page by its cursor and adds it, a row seen twice once", async () => {
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockResolvedValueOnce(aPage([anOffer(), aService()]));
    await renderRoute(anOwner());
    await click("Show more");
    expect(api.readOffers).toHaveBeenLastCalledWith("branch-1", NO_FILTER, "c2", PERSON);
    expect(screen.getAllByRole("rowheader")).toHaveLength(2);
    expect(screen.queryByRole("button", { name: "Show more" })).toBeNull();
  });

  it("asks once while Show more is on its way, and says when it failed", async () => {
    const next = later<OfferOutcome<OfferPage>>();
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockReturnValueOnce(next.promise);
    await renderRoute(anOwner());
    await click("Show more");
    expect(screen.getByRole("button", { name: "Show more" })).toBeDisabled();
    fireEvent.click(screen.getByRole("button", { name: "Show more" }));
    expect(api.readOffers).toHaveBeenCalledTimes(2);
    await act(async () => next.settle({ status: "offline" }));
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load more. Try again.");
    expect(rowTitle("Ceiling fan")).toBeVisible();
  });

  it("reads as many pages again when the person comes back to the tab", async () => {
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockResolvedValueOnce(aPage([aService()], "c3"));
    await renderRoute(anOwner());
    await click("Show more");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer({ title: "Table fan" })], "c2"));
    api.readOffers.mockResolvedValueOnce(aPage([aService()], "c3"));
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(api.readOffers).toHaveBeenNthCalledWith(3, "branch-1", NO_FILTER, null, PERSON);
    expect(api.readOffers).toHaveBeenNthCalledWith(4, "branch-1", NO_FILTER, "c2", PERSON);
    expect(rowTitle("Table fan")).toBeVisible();
    expect(screen.getAllByRole("rowheader")).toHaveLength(2);
  });

  it("holds Show more back while a re-read is on its way (architect hook)", async () => {
    const reread = later<OfferOutcome<OfferPage>>();
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockReturnValueOnce(reread.promise);
    await renderRoute(anOwner());
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(screen.getByRole("button", { name: "Show more" })).toBeDisabled();
    await act(async () => reread.settle(aPage([anOffer({ title: "Table fan" })], "c2")));
    expect(screen.getByRole("button", { name: "Show more" })).toBeEnabled();
    expect(rowTitle("Table fan")).toBeVisible();
  });

  it("drops a Show more answer that comes after a re-read began", async () => {
    const next = later<OfferOutcome<OfferPage>>();
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockReturnValueOnce(next.promise);
    await renderRoute(anOwner());
    await click("Show more");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    await act(async () => window.dispatchEvent(new Event("focus")));
    await act(async () => next.settle(aPage([aService()])));
    expect(rowTitle("Blouse stitching")).toBeNull();
    expect(screen.getByRole("button", { name: "Show more" })).toBeEnabled();
  });

  it("says nothing of a failed Show more once another filter is asked for", async () => {
    const filtered = later<OfferOutcome<OfferPage>>();
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockResolvedValueOnce({ status: "offline" });
    await renderRoute(anOwner());
    await click("Show more");
    expect(screen.getByText("We couldn't load more. Try again.")).toBeVisible();
    api.readOffers.mockReturnValueOnce(filtered.promise);
    fireEvent.change(screen.getByLabelText("Search by name, brand, model or SKU"), {
      target: { value: "fan" },
    });
    await click("Search");
    expect(screen.queryByText("We couldn't load more. Try again.")).toBeNull();
  });

  it("stops at the last page while reading again", async () => {
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockResolvedValueOnce(aPage([aService()], "c3"));
    await renderRoute(anOwner());
    await click("Show more");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()]));
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(api.readOffers).toHaveBeenCalledTimes(3);
    expect(screen.getAllByRole("rowheader")).toHaveLength(1);
  });

  it("keeps the rows when a re-read fails, and replaces them when it is not found", async () => {
    await renderRoute(anOwner());
    api.readOffers.mockResolvedValueOnce({ status: "unavailable" });
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(rowTitle("Ceiling fan")).toBeVisible();
    api.readOffers.mockResolvedValueOnce({ status: "not-found" });
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(rowTitle("Ceiling fan")).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("you don't have access");
  });

  it("says a first read it couldn't make, and reads again on Try again", async () => {
    api.readOffers.mockResolvedValueOnce({ status: "unavailable" });
    await renderRoute(anOwner());
    await click("Try again");
    expect(rowTitle("Ceiling fan")).toBeVisible();
  });

  it("treats a list answered as blocked or too large as unavailable", async () => {
    api.readOffers.mockResolvedValueOnce({ status: "too-large" });
    await renderRoute(anOwner());
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load this. Try again.");
  });

  it("shows loading until the first page comes", async () => {
    api.readOffers.mockReturnValue(new Promise(() => {}));
    await renderRoute(anOwner());
    expect(screen.getByRole("heading", { level: 1 })).toBeVisible();
    expect(document.querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it("stops listening for focus when the page goes", async () => {
    const added = vi.spyOn(window, "addEventListener");
    const removed = vi.spyOn(window, "removeEventListener");
    await renderRoute(anOwner());
    const [, listener] = added.mock.calls.find(([type]) => type === "focus")!;
    cleanup();
    expect(removed).toHaveBeenCalledWith("focus", listener);
    added.mockRestore();
    removed.mockRestore();
  });
});

describe("the page's title and names", () => {
  it("names the page by the branch and the business, Kannada names marked", async () => {
    auth.session = signedIn("kn");
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ nameKn: "ಜಯನಗರ" })],
    });
    await renderRoute(anOwner());
    expect(screen.getByRole("heading", { level: 1 }).querySelector("bdi")).toHaveAttribute(
      "lang",
      "kn",
    );
    expect(document.title).toMatch(/ಜಯನಗರ/);
  });

  it("says a product whose stock was never set is Not sure", async () => {
    api.readOffers.mockResolvedValue(
      aPage([
        anOffer({
          stock: { status: null, quantity: null, confirmedAt: daysAgo(400), freshness: "STALE" },
        }),
      ]),
    );
    await renderRoute(anEditor());
    expect(rowOf("Ceiling fan").getByText("Not sure", { selector: "span" })).toBeVisible();
  });
});
