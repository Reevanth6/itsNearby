import { act, cleanup, fireEvent, screen, within } from "@testing-library/react";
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
import { anOwner, aPage, fans, later, renderRoute, rowOf, written } from "./catalog-test-kit";
import { click, signedIn, standInForDialogs } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";

// ST-053 slice e1, SCR-WP-09 after the UX and security reviews of slice e1: what the status
// says, where focus goes, the stock and the delete sheet (security S-87, S-88; UX review).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
// The URL's filters as the test sets them: router.replace changes nothing until it does.
const route = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog",
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
  useSearchParams: () => route.params,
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

/** The list's own status region; a loading list keeps one of its own. */
const status = () => document.querySelector<HTMLElement>(".catalog-status");
let restoreDialogs: () => void;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  restoreDialogs = standInForDialogs();
  auth.session = signedIn();
  route.params = new URLSearchParams();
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

describe("what the status says, and where focus goes (UX review 5, 16, 17, 18; S-87)", () => {
  it("says Saving while a write is on its way, then what was done", async () => {
    const answer = later<OfferOutcome<Written>>();
    api.confirmOffer.mockReturnValueOnce(answer.promise);
    await renderRoute(anOwner());
    await click("Price still correct");
    expect(status()).toHaveTextContent("Saving…");
    await act(async () => answer.settle(written(anOffer({ version: 6 }))));
    expect(status()).toHaveTextContent("Price confirmed for Ceiling fan.");
  });

  it("names the offer in the status in its own <bdi>, never joined (S-87)", async () => {
    api.confirmOffer.mockResolvedValueOnce(written(anOffer({ version: 6 })));
    await renderRoute(anOwner());
    await click("Price still correct");
    const name = status()?.querySelector("bdi");
    expect(name).toHaveTextContent("Ceiling fan");
    expect(name).not.toHaveAttribute("lang");
  });

  it("marks an English title on a Kannada page, and a Kannada one as Kannada (UX 16)", async () => {
    auth.session = signedIn("kn");
    api.readOffers.mockResolvedValue(aPage([anOffer(), aService({ titleKn: "ಬ್ಲೌಸ್ ಹೊಲಿಗೆ" })]));
    await renderRoute(anOwner());
    const [fan, tailoring] = screen
      .getAllByRole("rowheader")
      .map((row) => row.querySelector("bdi"));
    expect(fan).toHaveAttribute("lang", "en");
    expect(tailoring).toHaveAttribute("lang", "kn");
  });

  it("describes each row's buttons by the row's title (UX 17)", async () => {
    await renderRoute(anOwner());
    const button = screen.getByRole("button", { name: "Price still correct" });
    expect(button).toHaveAccessibleDescription("Ceiling fan");
  });

  it("says how many rows the filters found once they are read", async () => {
    await renderRoute(anOwner());
    await search("fan");
    expect(status()).toHaveTextContent("2 items shown");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()]));
    await search("ceiling");
    expect(status()).toHaveTextContent("1 item shown");
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    await search("breeze");
    expect(status()).toHaveTextContent("The first 1 shown – Show more lists the rest");
    api.readOffers.mockResolvedValueOnce(aPage([]));
    await search("none");
    expect(status()).toHaveTextContent("Nothing here matches these filters.");
  });

  it("says the asked filter's count, not the last one's, as the URL catches up", async () => {
    await renderRoute(anOwner());
    fireEvent.change(screen.getByLabelText("Status"), { target: { value: "DRAFT" } });
    await click("Search");
    expect(status()).toHaveTextContent("");
    api.readOffers.mockResolvedValueOnce(aPage([aService({ status: "DRAFT" })]));
    route.params = new URLSearchParams("status=DRAFT");
    await act(async () => window.dispatchEvent(new Event("focus")));
    expect(status()).toHaveTextContent("1 item shown");
  });

  it("says nothing of a count when the filters' read fails; the refusal says itself", async () => {
    await renderRoute(anOwner());
    api.readOffers.mockResolvedValueOnce({ status: "unavailable" });
    await search("fan");
    expect(status()).toHaveTextContent("");
    expect(screen.getByRole("button", { name: "Try again" })).toBeVisible();
  });

  it("drops what was done when the filters change, and says what they found", async () => {
    api.confirmOffer.mockResolvedValueOnce(written(anOffer({ version: 6 })));
    await renderRoute(anOwner());
    await click("Price still correct");
    const next = later<OfferOutcome<OfferPage>>();
    api.readOffers.mockReturnValueOnce(next.promise);
    await search("fan");
    expect(status()).toHaveTextContent("");
    await act(async () => next.settle(aPage([anOffer()])));
    expect(status()).toHaveTextContent("1 item shown");
  });

  it("moves focus to the list's title after Clear filters, which goes with them", async () => {
    await renderRoute(anOwner());
    api.readOffers.mockResolvedValueOnce(aPage([]));
    await search("none");
    await click("Clear filters");
    expect(document.activeElement?.id).toBe("catalog-title");
  });

  it("moves focus to the first row Show more added, as the button goes", async () => {
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockResolvedValueOnce(aPage([aService()]));
    await renderRoute(anOwner());
    await click("Show more");
    expect(document.activeElement?.id).toBe("offer-offer-2-title");
  });

  it("leaves focus alone when Show more failed", async () => {
    api.readOffers.mockResolvedValueOnce(aPage([anOffer()], "c2"));
    api.readOffers.mockResolvedValueOnce({ status: "unavailable" });
    await renderRoute(anOwner());
    const button = screen.getByRole("button", { name: "Show more" });
    button.focus();
    await click("Show more");
    expect(document.activeElement).toBe(button);
  });

  it("isolates the branch and the business in the page's title (S-87)", async () => {
    await renderRoute(anOwner());
    expect(document.title).toBe(
      `Products and services – \u2068Jayanagar\u2069 – \u2068Meera Tailors\u2069 – ${BRAND_NAME}`,
    );
  });
});

describe("the stock and the delete sheet (UX review 1, 4, 9, 12; S-88)", () => {
  it("says what customers see of stale stock, and stands it out from a fresh one", async () => {
    const stale = { ...anOffer().stock!, freshness: "STALE" };
    api.readOffers.mockResolvedValue(aPage([anOffer({ stock: stale })]));
    await renderRoute(anOwner());
    const line = screen.getByText(
      /^Not recently confirmed – customers see “Stock not recently confirmed” instead/,
    );
    expect(line).not.toHaveClass("muted");
    expect(rowOf("Ceiling fan").getByText(/\(last confirmed /)).toBeVisible();
  });

  it("shows a fresh stamp quietly", async () => {
    await renderRoute(anOwner());
    expect(rowOf("Ceiling fan").getByText(/^Confirmed yesterday/)).toHaveClass("muted");
  });

  it("never saves Not sure: an unset stock asks for a choice first", async () => {
    const unset = { ...anOffer().stock!, status: "UNKNOWN" };
    api.readOffers.mockResolvedValue(aPage([anOffer({ stock: unset })]));
    api.confirmOffer.mockResolvedValueOnce(written(anOffer({ version: 6 })));
    await renderRoute(anOwner());
    const select = screen.getByLabelText("Stock for Ceiling fan");
    expect(select).toHaveValue("");
    const choices = within(select)
      .getAllByRole("option")
      .map((option) => option.textContent);
    expect(choices).toEqual([
      "Choose stock",
      "In stock",
      "Low stock",
      "Out of stock",
      "More stock on the way",
    ]);
    expect(screen.getByRole("button", { name: "Save stock" })).toBeDisabled();
    fireEvent.change(select, { target: { value: "IN_STOCK" } });
    await click("Save stock");
    expect(api.confirmOffer.mock.calls[0][1]).toEqual({
      fields: ["STOCK"],
      stockStatus: "IN_STOCK",
    });
  });

  it("drops a lost stock save's Try again once another stock is chosen (S-88)", async () => {
    api.confirmOffer.mockResolvedValueOnce({ status: "offline" });
    await renderRoute(anOwner());
    const select = screen.getByLabelText("Stock for Ceiling fan");
    fireEvent.change(select, { target: { value: "OUT_OF_STOCK" } });
    await click("Save stock");
    expect(screen.getByRole("button", { name: "Try again" })).toBeVisible();
    fireEvent.change(select, { target: { value: "IN_STOCK" } });
    expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
  });

  it("keeps a lost price's Try again when the stock chosen changes", async () => {
    api.confirmOffer.mockResolvedValueOnce({ status: "offline" });
    await renderRoute(anOwner());
    await click("Price still correct");
    fireEvent.change(screen.getByLabelText("Stock for Ceiling fan"), {
      target: { value: "LOW_STOCK" },
    });
    expect(screen.getByRole("button", { name: "Try again" })).toBeVisible();
  });

  it("offers pause instead of a delete only where pause can be done", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer(), aService({ status: "DRAFT" })]));
    await renderRoute(anOwner());
    await click("Delete", rowOf("Ceiling fan").getByRole("group"));
    expect(screen.getByRole("dialog")).toHaveTextContent(/pause it instead/);
    await click("Keep it as it is");
    await click("Delete", rowOf("Blouse stitching").getByRole("group"));
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveTextContent("This can't be undone: it leaves this list for good.");
    expect(dialog).not.toHaveTextContent(/pause/);
  });

  it("isolates the title in the delete sheet's heading (S-87)", async () => {
    await renderRoute(anOwner());
    await click("Delete", rowOf("Ceiling fan").getByRole("group"));
    const heading = screen.getByRole("heading", { name: "Delete Ceiling fan?" });
    expect(heading.querySelector("bdi")).toHaveTextContent("Ceiling fan");
  });
});

async function search(text: string) {
  fireEvent.change(screen.getByLabelText("Search by name, brand, model or SKU"), {
    target: { value: text },
  });
  await click("Search");
}
