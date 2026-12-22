import { act, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import type { OfferNoticeStore } from "../offer-notice";
import { aFan, button, noButton, read, renderEdit, wrote } from "./edit-page-kit";
import { aCategory } from "./editor-fixtures";
import { press, probe, type } from "./editor-page-kit";
import { validityWindowAt } from "./offer-dates";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { aDraftCreator, anEditor, anOwner } from "../catalog-test-kit";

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

const VALID_UNTIL = /^Valid until/;
const TITLE = "To show it to customers again:";
/** Ended at the end of 31 January 2020, India time. */
const ended = (offer: Partial<ProviderOffer> = {}) =>
  aFan({ status: "EXPIRED", validUntil: "2020-01-31T18:29:59Z", ...offer });
const box = () => screen.getByRole("region", { name: TITLE });
const steps = () =>
  within(box())
    .getAllByRole("listitem")
    .map((step) => step.textContent);
const later = () => validityWindowAt(new Date()).lastDay;

// ST-053 slice e3b, renewing an ended offer (design §43.11; D-E3-10, E3-UX7): the three steps,
// each with its state in words, and "Save and publish" only once the first two are done.
describe("renewing an ended offer (D-E3-10, E3-UX7)", () => {
  beforeEach(() => offers.readOffer.mockResolvedValue(read(ended())));

  it("E3-UX7 b, d: the box, the date it ended, and no Save and publish yet", async () => {
    await renderEdit(anOwner());
    expect(screen.getByRole("heading", { level: 2, name: TITLE })).toBeVisible();
    expect(steps()).toEqual([
      "Choose a new end date, or leave it empty for no end date. Go to the end date",
      "Confirm the price is still correct, or change it. Go to the price",
      "Once steps 1 and 2 are done, press “Save and publish”.",
    ]);
    // E3b-UX-M1, M2: the date field says when it ended, and promises nothing for a past date.
    expect(screen.getByLabelText(VALID_UNTIL)).toHaveAccessibleDescription(
      expect.stringContaining("Ended on 31 January 2020."),
    );
    expect(screen.queryByText(/^Once published, customers see it until/)).toBeNull();
    expect(noButton("Save and publish")).toBeNull();
    expect(button("Save changes")).toBeVisible();
  });

  it.each([
    ["a date from today", () => validityWindowAt(new Date()).firstDay],
    ["no end date", () => ""],
  ])("E3-UX7 c: %s marks the first step done", async (_name, date) => {
    await renderEdit(anOwner());
    await type(VALID_UNTIL, date());
    expect(steps()[0]).toMatch(/end date\. \(done\) Go to/);
    const isDated = date() !== "";
    expect(screen.queryAllByText(/^Once published, customers see it until/)).toHaveLength(
      isDated ? 1 : 0,
    );
    expect(steps()[1]).not.toMatch(/\(done\)/);
    expect(noButton("Save and publish")).toBeNull();
  });

  it("a date still past keeps the first step open", async () => {
    await renderEdit(anOwner());
    await type(VALID_UNTIL, "2020-03-01");
    expect(steps()[0]).not.toMatch(/\(done\)/);
  });

  it("E3-UX7 c: a changed price marks the second step done", async () => {
    await renderEdit(anOwner());
    await type(/^Price \(₹\)/, "2299");
    expect(steps()[1]).toMatch(/change it\. \(done\) Go to/);
  });

  it("D-E3-10: Price still correct and a new date, then Save and publish renews it", async () => {
    offers.confirmOffer.mockResolvedValue(wrote(ended({ version: 6 })));
    offers.updateOffer.mockResolvedValue(wrote(ended({ validUntil: null, version: 7 })));
    offers.changeOfferStatus.mockResolvedValue(read(aFan({ version: 8 })));
    await renderEdit(anOwner());
    await press("Price still correct");
    expect(offers.confirmOffer).toHaveBeenCalledTimes(1);
    expect(steps()[1]).toMatch(/\(done\)/);
    expect(noButton("Save and publish")).toBeNull();
    await type(VALID_UNTIL, "");
    await press("Save and publish");
    const [offer, change] = offers.changeOfferStatus.mock.calls[0]!;
    expect([(offer as ProviderOffer).version, change]).toEqual([7, "publish"]);
    expect(probe.store!.takeSaved(SCOPE)).toMatchObject({ isPublished: true, status: "PUBLISHED" });
  });

  it("E3-UX7 e: someone who can't publish is told to save", async () => {
    await renderEdit(aDraftCreator());
    expect(steps()[2]).toBe(
      "Save your changes. It can be published once your business's ownership is verified.",
    );
  });

  it("E3-UX7 b: each Go to moves focus to its field", async () => {
    await renderEdit(anOwner());
    await press("Go to the end date");
    expect(screen.getByLabelText(VALID_UNTIL)).toHaveFocus();
    await press("Go to the price");
    expect(screen.getByLabelText(/^Price \(₹\)/)).toHaveFocus();
  });

  it("an offer that hasn't ended shows no box", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ validUntil: `${later()}T18:29:59Z` })));
    await renderEdit(anOwner());
    expect(screen.queryByRole("region", { name: TITLE })).toBeNull();
    expect(screen.queryByText(/^Ended on/)).toBeNull();
  });
});

const quote = (offer: ProviderOffer) => ({
  ...offer,
  price: { ...offer.price, type: "QUOTE" as const, amount: null },
});
const put =
  (focus: "price" | "renew", offerId = "offer-1") =>
  (store: OfferNoticeStore) =>
    store.putFocus(SCOPE, offerId, focus);

// ST-053 slice e3b, where the list's "Change price" and "Renew" open the editor (S-104, E3-UX9):
// the entry is read once, for its own offer, and only by a page that can be changed.
describe("the start focus from the list (S-104, E3-UX9)", () => {
  it("Change price starts at the amount, and the entry is taken", async () => {
    await renderEdit(anOwner(), put("price"));
    expect(screen.getByLabelText(/^Price \(₹\)/)).toHaveFocus();
    expect(probe.store!.peekFocus(SCOPE, "offer-1")).toBeNull();
  });

  it("E3-UX9: a price with no amount starts at the price type chosen", async () => {
    offers.readOffer.mockResolvedValue(read(quote(aFan())));
    await renderEdit(anOwner(), put("price"));
    expect(screen.getByRole("radio", { name: /^Price on enquiry/ })).toHaveFocus();
  });

  it("E3b-UX-m4: a price type cleared starts at its first choice", async () => {
    detail.readOfferCategory.mockResolvedValue({
      status: "found",
      value: { ...fans, rules: { ...fans.rules, allowedPriceTypes: ["QUOTE", "HOURLY"] } },
    });
    await renderEdit(anOwner(), put("price"));
    expect(screen.getByRole("radio", { name: /^Price on enquiry/ })).not.toBeChecked();
    expect(screen.getByRole("radio", { name: /^Price on enquiry/ })).toHaveFocus();
  });

  it("Renew starts at the box's title", async () => {
    offers.readOffer.mockResolvedValue(read(ended()));
    await renderEdit(anOwner(), put("renew"));
    expect(screen.getByRole("heading", { level: 2, name: TITLE })).toHaveFocus();
  });

  it("Renew on an offer no longer ended starts nowhere", async () => {
    await renderEdit(anOwner(), put("renew"));
    expect(document.body).toHaveFocus();
  });

  it("an entry for another offer is left for it", async () => {
    await renderEdit(anOwner(), put("price", "offer-2"));
    expect(screen.getByLabelText(/^Price \(₹\)/)).not.toHaveFocus();
    expect(probe.store!.peekFocus(SCOPE, "offer-2")).toBe("price");
  });

  it("a page that can't be changed takes the entry and starts nowhere", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "SUSPENDED" })));
    await renderEdit(anEditor(), put("price"));
    expect(screen.queryByLabelText(/^Price \(₹\)/)).toBeNull();
    expect(probe.store!.peekFocus(SCOPE, "offer-1")).toBeNull();
  });

  it("drawn again, the page doesn't take focus again", async () => {
    const drawn = await renderEdit(anOwner(), put("price"));
    act(() => button("Save changes").focus());
    await drawn.again();
    expect(button("Save changes")).toHaveFocus();
  });
});
