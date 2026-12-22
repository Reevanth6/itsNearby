import { act, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, button, LIST_PATH, read, renderEdit, said, wrote } from "./edit-page-kit";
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
const SCOPE = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };
const NAME = /^Name \(Required\)/;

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

const priceAt = (amount: number, offer: Partial<ProviderOffer> = {}) =>
  aFan({ price: { ...aFan().price!, amount }, ...offer });

const named = (title: string, offer: Partial<ProviderOffer> = {}) =>
  aFan({ title, titleOverride: title, ...offer });
/** A group's line as the summary words it: its name isolated (S-109). */
const line = (group: string, rest: string) => `\u2068${group}\u2069${rest}`;
const LOST = "We couldn't tell whether your changes were saved, so we loaded the latest version.";

// ST-053 slice e3a, "Save and publish" (design §43.11 item 14; D-E3-6; S-107, S-111, S-112;
// E3-UX11, E3-UX-B3): the PATCH, then publish at its answer's version, and every way it ends.
describe("Save and publish (D-E3-6, E3-UX11)", () => {
  it("publishes at the PATCH answer's version, and says it's published", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValue(
      wrote(aFan({ status: "DRAFT", title: "My fan", titleOverride: "My fan", version: 6 })),
    );
    offers.changeOfferStatus.mockResolvedValue(
      read(aFan({ title: "My fan", titleOverride: "My fan", version: 7 })),
    );
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save and publish");
    const [offer, change] = offers.changeOfferStatus.mock.calls[0]!;
    expect([(offer as ProviderOffer).version, change]).toEqual([6, "publish"]);
    expect(probe.store!.takeSaved(SCOPE)).toMatchObject({ isPublished: true, status: "PUBLISHED" });
  });

  it("with nothing changed it publishes alone", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    offers.changeOfferStatus.mockResolvedValue(read(aFan()));
    await renderEdit(anOwner());
    await press("Save and publish");
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect((offers.changeOfferStatus.mock.calls[0]![0] as ProviderOffer).version).toBe(5);
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
  });

  it("a publish blocked after the PATCH says saved, not published, with its checks", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    const saved = aFan({ status: "DRAFT", title: "My fan", titleOverride: "My fan", version: 6 });
    offers.updateOffer.mockResolvedValue(wrote(saved));
    offers.changeOfferStatus.mockResolvedValue({
      status: "blocked",
      fields: [{ field: "stock", code: "stock_missing" }],
    });
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save and publish");
    expect(
      screen.getByText("Your changes were saved, but it can't be published yet:"),
    ).toBeVisible();
    expect(route.push).not.toHaveBeenCalled();
    // The PATCH's answer is the base now: nothing left to send.
    await press("Save changes");
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
  });

  it("a blocked publish with nothing changed lists the checks, not 'saved'", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.changeOfferStatus.mockResolvedValue({
      status: "blocked",
      fields: [{ field: "price", code: "price_missing" }],
    });
    await renderEdit(anOwner());
    await press("Save and publish");
    expect(screen.queryByText(/were saved/)).toBeNull();
    expect(route.push).not.toHaveBeenCalled();
  });

  it("a publish refused after the PATCH keeps 'saved, not published'", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValue(wrote(aFan({ status: "DRAFT", version: 6 })));
    offers.changeOfferStatus.mockResolvedValue({ status: "refused", code: "something_else" });
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save and publish");
    expect(screen.getByText(/were saved, but it can't be published yet/)).toBeVisible();
  });

  it("a publish 412 after the PATCH re-reads, and says saved, not published", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValue(
      wrote(aFan({ status: "DRAFT", title: "My fan", titleOverride: "My fan", version: 6 })),
    );
    offers.changeOfferStatus.mockResolvedValue({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(
      read(aFan({ status: "DRAFT", title: "My fan", titleOverride: "My fan", version: 7 })),
    );
    await type(NAME, "My fan");
    await press("Save and publish");
    expect(offers.readOffer).toHaveBeenCalledTimes(2);
    // E3-UX-B3: with nothing to fix, the heading says what to do next.
    expect(
      screen.getByText(/were saved, but it isn't published yet. Press “Save and publish”/),
    ).toBeVisible();
  });

  it("S-111: a publish 412 after the PATCH, the price moved, names the price", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValue(
      wrote(aFan({ status: "DRAFT", title: "My fan", titleOverride: "My fan", version: 6 })),
    );
    offers.changeOfferStatus.mockResolvedValue({ status: "conflict" });
    await renderEdit(anOwner());
    const moved = aFan({ status: "DRAFT", title: "My fan", titleOverride: "My fan", version: 7 });
    offers.readOffer.mockResolvedValue(
      read({ ...moved, price: { ...moved.price!, amount: 2299 } }),
    );
    await type(NAME, "My fan");
    await press("Save and publish");
    const summary = screen.getByRole("group", {
      name: "This was changed elsewhere while you had it open.",
    });
    expect(summary).toHaveFocus();
    expect(
      within(summary).getByText(/were saved, but it isn't published yet. Press “Save and publish”/),
    ).toBeVisible();
    expect(
      within(summary).getByRole("button", {
        name: "\u2068Price\u2069: updated to what's saved now.",
      }),
    ).toBeVisible();
  });

  it("a lost publish found published is done; else it says it couldn't save", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    offers.changeOfferStatus.mockResolvedValue({ status: "offline" });
    const drawn = await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(aFan({ version: 6 })));
    await press("Save and publish");
    expect(probe.store!.takeSaved(SCOPE)).toMatchObject({ isPublished: true });
    drawn.unmount();
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    await renderEdit(anOwner());
    await press("Save and publish");
    expect(said().textContent).toMatch(/couldn't save|wasn't saved/i);
  });

  it("a publish 412 where nothing moved still says it was changed elsewhere", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    offers.changeOfferStatus.mockResolvedValue({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED", version: 6 })));
    await press("Save and publish");
    const summary = screen.getByRole("group", {
      name: "This was changed elsewhere while you had it open.",
    });
    expect(summary).toHaveFocus();
    expect(within(summary).queryByRole("listitem")).toBeNull();
    expect(within(summary).queryByText(/were saved/)).toBeNull();
  });

  it("a publish 412 with nothing changed re-reads and shows what moved", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "PAUSED" })));
    offers.changeOfferStatus.mockResolvedValue({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(priceAt(2299, { status: "PAUSED", version: 6 })));
    await press("Save and publish");
    const summary = screen.getByRole("group", {
      name: "This was changed elsewhere while you had it open.",
    });
    expect(summary).toHaveFocus();
    expect(
      within(summary).getByText(
        "Price: updated to what's saved now.".replace(/Price/, "\u2068Price\u2069"),
      ),
    ).toBeVisible();
  });

  it("S-107: a sign-out between the PATCH and the publish sends no publish", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    const patch = later<OfferOutcome<Written>>();
    offers.updateOffer.mockReturnValue(patch.promise);
    const drawn = await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save and publish");
    // The shell drops the page on a sign-out; its guard aborts what the page had out.
    await drawn.leave();
    await act(async () => patch.settle(wrote(aFan({ status: "DRAFT", version: 6 }))));
    expect(offers.changeOfferStatus).not.toHaveBeenCalled();
    expect(route.push).not.toHaveBeenCalled();
  });

  it("a publish answered signed-out offers sign-in, and keeps the form", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValue(wrote(aFan({ status: "DRAFT", version: 6 })));
    offers.changeOfferStatus.mockResolvedValue({ status: "signed-out" });
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await press("Save and publish");
    expect(screen.getByRole("link", { name: /Sign in/ })).toBeVisible();
    expect(button("Save changes")).toHaveAttribute("aria-disabled", "true");
  });
});

describe("a 'Save and publish' PATCH found landed (D-E3-6, S-111)", () => {
  it("D-E3-6: Save and publish whose PATCH is found landed says saved, not published", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValueOnce({ status: "offline" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(named("My fan", { status: "DRAFT", version: 6 })));
    await type(NAME, "My fan");
    await press("Save and publish");
    expect(offers.changeOfferStatus).not.toHaveBeenCalled();
    expect(
      screen.getByText(/were saved, but it isn't published yet. Press “Save and publish”/),
    ).toBeVisible();
    // Only the name moved, and it is mine: there is nothing changed elsewhere to name (S-111).
    expect(screen.queryByRole("group", { name: LOST })).toBeNull();
  });

  it("S-111: a landed PATCH names what else moved, under saved not published", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    offers.updateOffer.mockResolvedValueOnce({ status: "offline" });
    await renderEdit(anOwner());
    const landed = named("My fan", { status: "DRAFT", version: 6 });
    offers.readOffer.mockResolvedValue(
      read({ ...landed, price: { ...landed.price!, amount: 2299 } }),
    );
    await type(NAME, "My fan");
    await press("Save and publish");
    expect(offers.changeOfferStatus).not.toHaveBeenCalled();
    const summary = screen.getByRole("group", { name: LOST });
    expect(summary).toHaveFocus();
    expect(
      within(summary).getByText(/were saved, but it isn't published yet. Press “Save and publish”/),
    ).toBeVisible();
    expect(
      within(summary).getByText(line("Price", ": updated to what's saved now.")),
    ).toBeVisible();
  });
});
