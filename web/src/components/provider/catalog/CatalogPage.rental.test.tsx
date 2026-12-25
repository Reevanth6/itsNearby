import { act, cleanup, fireEvent } from "@testing-library/react";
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
import { aRental, anOffer, daysAgo, NOW } from "./catalog-fixtures";
import { anOwner, aPage, fans, renderRoute, rowOf, written } from "./catalog-test-kit";
import { click, PERSON, signedIn, standInForDialogs } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";

// ST-111 (RENT-03, DEC-086; design §4): a rental's availability in the owner's list: one tap each,
// sent as every confirmation is (S-75).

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
  api.readOffers.mockReset().mockResolvedValue(aPage([aRental(), anOffer()]));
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

const row = () => rowOf("Honda Activa");
const button = (name: string) => row().getByRole("button", { name });
const pressed = () =>
  row()
    .getAllByRole("button", { pressed: true })
    .map((item) => item.textContent);
const show = (...offer: Parameters<typeof aRental>) => {
  api.readOffers.mockResolvedValue(aPage([aRental(...offer)]));
  return renderRoute(anOwner());
};
const pick = (value: string) =>
  act(async () => fireEvent.change(row().getByLabelText(/available from/), { target: { value } }));

describe("a rental's availability", () => {
  it("shows what was said, how long customers see it, and is on no other item", async () => {
    await renderRoute(anOwner());

    expect(pressed()).toEqual(["Available now"]);
    // Confirmed yesterday, for five days: 21 December here.
    expect(row().getByText("Confirmed yesterday. Customers see it until 25 Dec.")).toBeVisible();
    expect(row().getByRole("group", { name: "Is Honda Activa available?" })).toBeVisible();
    expect(row().queryByRole("button", { name: "Still available" })).toBeNull();
    expect(rowOf("Ceiling fan").queryByRole("button", { name: "Available now" })).toBeNull();
  });

  it("says Not available in one tap, at the version shown", async () => {
    api.confirmOffer.mockResolvedValue(
      written(aRental({ state: "UNAVAILABLE", currentUntil: null }, { version: 6 })),
    );
    await renderRoute(anOwner());
    await act(async () => fireEvent.click(button("Not available")));

    expect(api.confirmOffer).toHaveBeenCalledWith(
      { id: "offer-3", version: 5 },
      { fields: ["AVAILABILITY"], availability: "UNAVAILABLE" },
      expect.stringMatching(/^key-/),
      PERSON,
    );
    expect(pressed()).toEqual(["Not available"]);
    expect(row().getByText("Stays this way until you change it.")).toBeVisible();
    expect(status()).toHaveTextContent("Availability saved for Honda Activa.");
  });

  it("says Available now in one tap once it is back", async () => {
    api.confirmOffer.mockResolvedValue(written(aRental({}, { version: 6 })));
    await show({ state: "UNAVAILABLE", currentUntil: null });
    await act(async () => fireEvent.click(button("Available now")));
    expect(api.confirmOffer.mock.calls[0]?.[1]).toEqual({
      fields: ["AVAILABILITY"],
      availability: "AVAILABLE",
    });
    expect(pressed()).toEqual(["Available now"]);
  });

  it("takes a date after today within a year, and sends it only when saved", async () => {
    api.confirmOffer.mockResolvedValue(
      written(aRental({ state: "FROM_DATE", availableFrom: "2026-12-28" }, { version: 6 })),
    );
    await renderRoute(anOwner());
    await act(async () => fireEvent.click(button("From a date")));
    expect(pressed()).toEqual(["From a date"]);
    expect(api.confirmOffer).not.toHaveBeenCalled();
    for (const day of ["", "2026-12-21", "2027-12-22"]) {
      await pick(day);
      expect(button("Save the date")).toBeDisabled();
    }
    for (const day of ["2026-12-22", "2027-12-21", "2026-12-28"]) {
      await pick(day);
      expect(button("Save the date")).toBeEnabled();
    }

    await act(async () => fireEvent.click(button("Save the date")));

    expect(api.confirmOffer.mock.calls[0]?.[1]).toEqual({
      fields: ["AVAILABILITY"],
      availability: "FROM_DATE",
      availableFrom: "2026-12-28",
    });
    expect(row().getByText("Customers see: Available from 28 Dec.")).toBeVisible();
    // The day saved can't be saved again.
    expect(button("Save the date")).toBeDisabled();
  });

  it("asks again after five days, and one tap says it is still available", async () => {
    api.confirmOffer.mockResolvedValue(written(aRental({}, { version: 6 })));
    await show({ state: "NOT_CONFIRMED", confirmedAt: daysAgo(6), currentUntil: null });
    expect(row().queryAllByRole("button", { pressed: true })).toEqual([]);
    expect(
      row().getByText("Last confirmed 6 days ago. Customers see: Not recently confirmed."),
    ).toBeVisible();

    await click("Still available");

    expect(api.confirmOffer.mock.calls[0]?.[1]).toEqual({
      fields: ["AVAILABILITY"],
      availability: "AVAILABLE",
    });
    expect(pressed()).toEqual(["Available now"]);
  });

  it("asks a new rental, with nothing to say again", async () => {
    await show({ state: "NOT_CONFIRMED", confirmedAt: null, currentUntil: null });
    expect(row().getByText("Tell customers whether they can rent it now.")).toBeVisible();
    expect(row().queryByRole("button", { name: "Still available" })).toBeNull();
  });

  it("asks whether one due back is available, and presses nothing for it", async () => {
    await show({ state: "DUE_BACK", availableFrom: "2026-12-21", currentUntil: null });
    expect(row().getByText("Was due back on 21 Dec. Is it available?")).toBeVisible();
    expect(row().queryAllByRole("button", { pressed: true })).toEqual([]);
  });

  it("keeps a lost answer for Try again, as it was", async () => {
    api.confirmOffer.mockResolvedValue({ status: "offline" });
    await renderRoute(anOwner());
    await act(async () => fireEvent.click(button("Not available")));
    await click("Try again");
    const [first, again] = api.confirmOffer.mock.calls;
    expect(again).toEqual(first);
  });

  it("only says it to a person who can't change it", async () => {
    api.readOffers.mockResolvedValue(aPage([aRental()]));
    await renderRoute(anOwner({ managementStatus: "UNMANAGED" }));
    expect(row().getByText(/^Confirmed yesterday\. Customers see it/)).toBeVisible();
    expect(row().queryByRole("button", { name: "Available now" })).toBeNull();
  });
});
