import { act, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, button, noButton, read, renderEdit, said, wrote } from "./edit-page-kit";
import { aCategory } from "./editor-fixtures";
import { press, probe, type } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { anOwner, later } from "../catalog-test-kit";

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const route = vi.hoisted(() => ({ push: vi.fn<(href: string) => void>() }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1", offerId: "offer-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog/offer-1",
  useRouter: () => ({ push: route.push, replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
}));
const provider = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  readBranch: vi.fn(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => provider);
const detail = vi.hoisted(() => ({
  readOfferCategory: vi.fn<(id: string, locale: string) => Promise<OfferCategoryRead>>(),
}));
vi.mock("@/lib/offer-category", () => detail);
const offers = vi.hoisted(() => ({
  readOffer: vi.fn<(id: string) => Promise<OfferOutcome<ProviderOffer>>>(),
  updateOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
  confirmOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
  changeOfferStatus: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<ProviderOffer>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  ...offers,
}));

const fans = aCategory({ id: "category-1" });
const NAME = /^Name \(Required\)/;
const PRICE = /^Price \(₹\)/;
const SCOPE = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  detail.readOfferCategory.mockReset().mockResolvedValue({ status: "found", value: fans });
  offers.readOffer.mockReset().mockResolvedValue(read(aFan()));
  offers.updateOffer.mockReset();
  offers.confirmOffer.mockReset();
  offers.changeOfferStatus.mockReset();
});

/** The price confirmed today, at `version`. */
const confirmedAt = (version: number) =>
  aFan({
    version,
    price: { ...aFan().price!, confirmedAt: new Date().toISOString(), freshness: "FRESH" },
  });
const confirmCall = (index = 0) => {
  const [offer, body, key] = offers.confirmOffer.mock.calls[index]!;
  return { version: (offer as ProviderOffer).version, body, key };
};

// ST-053 slice e3a, "Still correct" inside the editor (design §43.11 items 10 and 13; D-E3-5;
// E3-UX3; S-75, S-105, S-106): the list's rules, a confirm moving the stamp and version only, the
// held attempt sent again at its own version, and a replay read again.
describe("the stamps and 'Still correct'", () => {
  it("confirms the price at the version read, moves stamp and version, focuses it", async () => {
    offers.confirmOffer.mockResolvedValue(wrote(confirmedAt(6)));
    await renderEdit(anOwner());
    const still = button("Price still correct");
    expect(still).toHaveAccessibleDescription(
      expect.stringContaining("Saving confirms only what you changed"),
    );
    // Stock was confirmed a day ago: it is fresh, so it has no "Still correct".
    expect(noButton("Stock still correct")).toBeNull();
    await type(NAME, "My fan");
    await press("Price still correct");
    expect(confirmCall()).toMatchObject({ version: 5, body: { fields: ["PRICE"] } });
    expect(said().textContent).toBe("Price confirmed for \u2068Ceiling fan\u2069.");
    expect(document.getElementById("edit-stamp-price")).toHaveFocus();
    expect(noButton("Price still correct")).toBeNull();
    // What was typed stays, and the next save goes at the confirm's version.
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
    offers.updateOffer.mockResolvedValue(wrote(aFan({ title: "My fan", titleOverride: "My fan" })));
    await press("Save changes");
    expect((offers.updateOffer.mock.calls[0]![0] as ProviderOffer).version).toBe(6);
    expect(probe.store!.takeSaved(SCOPE)).toMatchObject({ confirmed: ["price"] });
  });

  it("a changed price says what saving confirms, in place of 'Still correct'", async () => {
    await renderEdit(anOwner());
    await type(PRICE, "2299");
    expect(noButton("Price still correct")).toBeNull();
    expect(screen.getByText("Saving confirms the new price as correct today.")).toBeVisible();
  });

  it("stock not fresh confirms with the status held", async () => {
    const aging = {
      status: "LOW_STOCK" as const,
      quantity: 2,
      confirmedAt: "2026-11-01T00:00:00Z",
      freshness: "AGING" as const,
    };
    offers.readOffer.mockResolvedValue(read(aFan({ stock: aging })));
    offers.confirmOffer.mockResolvedValue(
      wrote(aFan({ stock: { ...aging, freshness: "FRESH" }, version: 6 })),
    );
    await renderEdit(anOwner());
    await press("Stock still correct");
    expect(confirmCall().body).toEqual({ fields: ["STOCK"], stockStatus: "LOW_STOCK" });
    expect(said().textContent).toBe("Stock saved for \u2068Ceiling fan\u2069.");
  });

  it("a lost confirm says so; the next press sends the same key at the same version", async () => {
    offers.confirmOffer
      .mockResolvedValueOnce({ status: "offline" })
      .mockResolvedValueOnce(wrote(confirmedAt(6)));
    await renderEdit(anOwner());
    await press("Price still correct");
    expect(said().textContent).toBe("Couldn't save – try again.");
    await press("Price still correct");
    expect(confirmCall(1)).toEqual(confirmCall(0));
    expect(said().textContent).toMatch(/^Price confirmed/);
  });

  it("a replayed confirm reads the offer again, and shows nothing when nothing moved", async () => {
    offers.confirmOffer.mockResolvedValue(wrote(confirmedAt(6), true));
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(confirmedAt(6)));
    await press("Price still correct");
    expect(offers.readOffer).toHaveBeenCalledTimes(2);
    expect(screen.queryByRole("group", { name: /changed elsewhere/ })).toBeNull();
    expect(noButton("Price still correct")).toBeNull();
  });

  it("a replay that finds a change elsewhere shows the summary", async () => {
    offers.confirmOffer.mockResolvedValue(wrote(confirmedAt(6), true));
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    offers.readOffer.mockResolvedValue(
      read(aFan({ title: "Their fan", titleOverride: "Their fan", version: 7 })),
    );
    await press("Price still correct");
    expect(
      screen.getByRole("group", { name: "This was changed elsewhere while you had it open." }),
    ).toBeVisible();
  });

  it("a confirm's 412 re-reads and shows what moved", async () => {
    offers.confirmOffer.mockResolvedValue({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(aFan({ version: 6 })));
    await press("Price still correct");
    expect(offers.readOffer).toHaveBeenCalledTimes(2);
    expect(
      screen.getByRole("group", { name: "This was changed elsewhere while you had it open." }),
    ).toHaveFocus();
  });

  it("a confirm refused says why, never 'reload'; a lock re-reads and locks", async () => {
    offers.confirmOffer.mockResolvedValueOnce({ status: "refused", code: "something_else" });
    await renderEdit(anOwner());
    await press("Price still correct");
    // E3-UX-B4: a reload would lose what was typed.
    expect(said().textContent).toBe("Couldn't save – try again.");
    offers.confirmOffer.mockResolvedValueOnce({
      status: "refused",
      code: "price_type_not_allowed",
    });
    await press("Price still correct");
    expect(said().textContent).toBe(
      "This category doesn't take this kind of price. Choose another.",
    );
    offers.confirmOffer.mockResolvedValueOnce({ status: "refused", code: "business_unmanaged" });
    await press("Price still correct");
    expect(
      screen.getByText("Your business must be verified before this can be changed."),
    ).toBeVisible();
  });

  it("an answer for another offer reads as not found", async () => {
    offers.confirmOffer.mockResolvedValue(wrote(aFan({ id: "offer-9" })));
    await renderEdit(anOwner());
    await press("Price still correct");
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
  });

  it("S-105: 'Still correct' is aria-disabled and sends nothing while a save is out", async () => {
    const answer = later<OfferOutcome<Written>>();
    offers.updateOffer.mockReturnValue(answer.promise);
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save changes");
    expect(button("Price still correct")).toHaveAttribute("aria-disabled", "true");
    await press("Price still correct");
    expect(offers.confirmOffer).not.toHaveBeenCalled();
    await act(async () => answer.settle({ status: "rate-limited", retryAfterSeconds: null }));
  });

  it("a person who may write but not confirm sees the stamp alone", async () => {
    await renderEdit(anOwner({ verificationStatus: "PENDING" }));
    expect(document.getElementById("edit-stamp-price")?.textContent).toMatch(
      /^Confirmed .* – check/,
    );
    expect(noButton("Price still correct")).toBeNull();
  });

  it("a confirm answered after the page went does nothing", async () => {
    const answer = later<OfferOutcome<Written>>();
    offers.confirmOffer.mockReturnValue(answer.promise);
    const drawn = await renderEdit(anOwner());
    await press("Price still correct");
    await drawn.leave();
    await act(async () => answer.settle(wrote(confirmedAt(6))));
    expect(offers.readOffer).toHaveBeenCalledTimes(1);
  });
});
