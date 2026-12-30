import { act, fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import OverviewPage from "@/app/(console)/provider/b/[businessId]/page";
import type { Session } from "@/lib/auth";
import type { ClaimsOutcome, ClaimSummary } from "@/lib/claims-api";
import type { ProviderOffer } from "@/lib/offers-api";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { BusinessWordsContext, GENERAL_WORDS, type BusinessWords } from "./business-words";
import { aRental, daysAgo, NOW } from "./catalog/catalog-fixtures";
import { aBranch, aBusiness } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// ST-111 (DEC-086; design §4): the rentals to check, first in "Needs your attention".

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
// What customers say is wrong has its own tests (ST-071, ShopReports.test.tsx).
vi.mock("@/lib/shop-reports-api", () => ({
  readShopReports: () => Promise.resolve({ status: "found", value: [] }),
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1" }));

type ReadBranches = (id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>;
const api = vi.hoisted(() => ({
  readBusinessBranches: vi.fn<ReadBranches>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => api);

const claimsApi = vi.hoisted(() => ({
  listClaims: vi.fn<() => Promise<ClaimsOutcome<ClaimSummary[]>>>(),
}));
vi.mock("@/lib/claims-api", () => claimsApi);

const offersApi = vi.hoisted(() => ({
  readOffers: vi.fn(),
  readOffer: vi.fn(),
  confirmOffer: vi.fn(),
}));
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  ...offersApi,
}));

vi.mock("./today/TodayBranch", () => ({
  TodayBranch: (props: { summary: BranchSummary; children: ReactNode }) => (
    <div data-testid="today" data-branch={props.summary.id}>
      {props.children}
    </div>
  ),
}));

const page = (items: ProviderOffer[]) => ({
  status: "found" as const,
  value: { items, nextCursor: null },
});
const old = aRental(
  { state: "NOT_CONFIRMED", confirmedAt: daysAgo(6), currentUntil: null },
  { id: "old", title: "Royal Enfield" },
);
const due = aRental(
  { state: "DUE_BACK", availableFrom: "2026-12-20", currentUntil: null },
  { id: "due", title: "TVS Jupiter" },
);
const fresh = aRental(
  { state: "NOT_CONFIRMED", confirmedAt: null, currentUntil: null },
  { id: "fresh", title: "Honda Dio" },
);

function signedIn(preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

const overview = (business: ProviderBusiness, words: BusinessWords) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BusinessWordsContext.Provider value={words}>
        <OverviewPage />
      </BusinessWordsContext.Provider>
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderOverview(business = aBusiness(), words = GENERAL_WORDS) {
  return act(async () => render(overview(business, words)));
}

beforeEach(() => {
  auth.session = signedIn();
  api.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  claimsApi.listClaims.mockReset().mockResolvedValue({ status: "found", value: [] });
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  offersApi.readOffer.mockReset();
  offersApi.confirmOffer.mockReset();
  offersApi.readOffers.mockReset().mockResolvedValue(page([old, due, fresh]));
  return () => vi.useRealTimers();
});

const heading = (count: number) =>
  screen.getByRole("heading", { name: `Needs your attention (${count})` });
const itemOf = (question: string | RegExp) =>
  within(screen.getByRole("link", { name: question }).closest("li")!);
const tap = (item: ReturnType<typeof itemOf>, name: string) =>
  act(async () => fireEvent.click(item.getByRole("button", { name })));
const ENFIELD = "Royal Enfield: is it still available?";
const JUPITER = "TVS Jupiter: was due back on 20 Dec. Is it available?";

describe("rentals to check", () => {
  it("are counted and asked about, each in its own words", async () => {
    await renderOverview();

    expect(heading(3)).toBeVisible();
    expect(offersApi.readOffers.mock.calls[0]?.slice(0, 2)).toEqual([
      "branch-1",
      expect.objectContaining({ status: "PUBLISHED", freshness: "STALE_AVAILABILITY" }),
    ]);
    expect(itemOf(ENFIELD).getByRole("button", { name: "Still available" })).toBeVisible();
    expect(itemOf(JUPITER).getByRole("button", { name: "Available now" })).toBeVisible();
    expect(itemOf(JUPITER).getByRole("button", { name: "Change the date" })).toBeVisible();
    const dio = itemOf("Honda Dio: is it available?");
    expect(dio.getByRole("button", { name: "Available now" })).toBeVisible();
    expect(dio.getByRole("button", { name: "From a date" })).toBeVisible();
    expect(screen.getByRole("link", { name: ENFIELD })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog/old",
    );
  });

  it("leave with one tap, and the count and the focus follow", async () => {
    offersApi.confirmOffer.mockResolvedValue({
      status: "found",
      value: {
        offer: aRental({}, { id: "old", title: "Royal Enfield", version: 6 }),
        isReplayed: false,
      },
    });
    await renderOverview();
    await tap(itemOf(ENFIELD), "Still available");

    expect(offersApi.confirmOffer.mock.calls[0]?.slice(0, 2)).toEqual([
      { id: "old", version: 5 },
      { fields: ["AVAILABILITY"], availability: "AVAILABLE" },
    ]);
    expect(screen.queryByRole("link", { name: ENFIELD })).toBeNull();
    expect(heading(2)).toHaveFocus();
    expect(screen.getByText(/^Availability saved for/)).toHaveTextContent("Royal Enfield");
  });

  it("take a new date without leaving the page", async () => {
    offersApi.confirmOffer.mockResolvedValue({
      status: "found",
      value: {
        offer: aRental(
          { state: "FROM_DATE", availableFrom: "2026-12-30" },
          { id: "due", version: 6 },
        ),
        isReplayed: false,
      },
    });
    await renderOverview();
    await tap(itemOf(JUPITER), "Change the date");
    await tap(itemOf(JUPITER), "Change the date");
    expect(itemOf(JUPITER).queryByLabelText(/available from/)).toBeNull();
    await tap(itemOf(JUPITER), "Change the date");
    const input = itemOf(JUPITER).getByLabelText(/available from/);
    expect(input).toHaveValue("");
    await act(async () => fireEvent.change(input, { target: { value: "2026-12-30" } }));
    await tap(itemOf(JUPITER), "Save the date");

    expect(offersApi.confirmOffer.mock.calls[0]?.[1]).toMatchObject({
      availableFrom: "2026-12-30",
    });
    expect(heading(2)).toBeVisible();
  });

  it("keep a refused one, with the refusal in focus", async () => {
    offersApi.confirmOffer.mockResolvedValue({ status: "offline" });
    await renderOverview();
    await tap(itemOf(ENFIELD), "Still available");

    expect(heading(3)).toBeVisible();
    expect(itemOf(ENFIELD).getByText("Couldn't save – try again.")).toBeVisible();
    expect(document.activeElement).toHaveTextContent("Couldn't save");
  });

  it("show five, and lead to the rest", async () => {
    const many = Array.from({ length: 6 }, (_, at) => ({ ...old, id: `old-${at}` }));
    offersApi.readOffers.mockResolvedValue(page(many));
    await renderOverview();
    expect(heading(6)).toBeVisible();
    expect(screen.getAllByRole("button", { name: "Still available" })).toHaveLength(5);
    expect(screen.getByRole("link", { name: "See all products and services" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog",
    );
  });

  it("lead a rental business to its items for rent (BUG-054)", async () => {
    const many = Array.from({ length: 6 }, (_, at) => ({ ...old, id: `old-${at}` }));
    offersApi.readOffers.mockResolvedValue(page(many));
    await renderOverview(aBusiness(), { kind: "rental", isStay: false });
    expect(screen.getByRole("link", { name: "See all items for rent" })).toBeVisible();
  });

  it("leave out what customers already read, whatever the API lists", async () => {
    offersApi.readOffers.mockResolvedValue(page([aRental(), { ...old, availability: null }]));
    await renderOverview();
    expect(heading(0)).toBeVisible();
    expect(screen.getByText("Nothing needs your attention.")).toBeVisible();
  });

  it("say nothing when they can't be read", async () => {
    offersApi.readOffers.mockResolvedValue({ status: "unavailable" });
    await renderOverview();
    expect(heading(0)).toBeVisible();
  });

  it("aren't asked of a person who can't answer", async () => {
    await renderOverview(aBusiness({ managementStatus: "UNMANAGED" }));
    expect(offersApi.readOffers).not.toHaveBeenCalled();
    expect(heading(0)).toBeVisible();
  });
});
