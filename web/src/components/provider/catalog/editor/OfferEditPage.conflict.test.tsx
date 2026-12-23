import { act, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import {
  aFan,
  button,
  LIST_PATH,
  noButton,
  read,
  renderEdit,
  said,
  sentBody,
  wrote,
} from "./edit-page-kit";
import { aCategory, aServiceCategory } from "./editor-fixtures";
import { press, probe, type } from "./editor-page-kit";
import { signedIn, standInForDialogs } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { aService } from "../catalog-fixtures";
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
const CHANGED = "This was changed elsewhere while you had it open.";
const LOST = "We couldn't tell whether your changes were saved, so we loaded the latest version.";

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
  return standInForDialogs();
});

const named = (title: string, offer: Partial<ProviderOffer> = {}) =>
  aFan({ title, titleOverride: title, ...offer });
const priceAt = (amount: number, offer: Partial<ProviderOffer> = {}) =>
  aFan({ price: { ...aFan().price!, amount }, ...offer });
/** A group's line as the summary words it: its name isolated (S-109). */
const line = (group: string, rest: string) => `\u2068${group}\u2069${rest}`;

/** The page read, the name typed, and Save answered with `answer`; the re-read is `next`. */
async function saveAnswered(answer: OfferOutcome<Written>, next: OfferOutcome<ProviderOffer>) {
  offers.updateOffer.mockResolvedValueOnce(answer);
  await renderEdit(anOwner());
  offers.readOffer.mockResolvedValue(next);
  await type(NAME, "My fan");
  await press("Save changes");
}

// ST-053 slice e3a, a save that met a newer version (design §43.11 items 11 to 14; D-E3, E3-UX4,
// E3-UX12, S-105, S-106): the re-read, the rebase and its flags, the held page and the locks.
describe("a 412 or a lost answer: re-read and rebase", () => {
  it("412: keeps my name, takes their price, says so in a focused summary", async () => {
    await saveAnswered({ status: "conflict" }, read(priceAt(2299, { version: 6 })));
    const summary = screen.getByRole("group", { name: CHANGED });
    expect(summary).toHaveFocus();
    expect(
      within(summary).getByText(line("Price", ": updated to what's saved now.")),
    ).toBeVisible();
    expect(within(summary).getByText(/Press “Save changes” when you're ready/)).toBeVisible();
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
    expect(screen.getByLabelText(PRICE)).toHaveValue("2299");
    offers.updateOffer.mockResolvedValueOnce(wrote(named("My fan", { version: 7 })));
    await press("Save changes");
    const [offer, body] = offers.updateOffer.mock.calls[1]!;
    expect([(offer as ProviderOffer).version, sentBody([offer, body])]).toEqual([
      6,
      { titleOverride: "My fan" },
    ]);
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
  });

  it("412 on the same group: mine kept and flagged, and 'Use the saved version'", async () => {
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(priceAt(2299, { version: 6 })));
    await type(PRICE, "2199");
    await press("Save changes");
    const summary = screen.getByRole("group", { name: CHANGED });
    const kept = line("Price", ": changed elsewhere. Your version is kept – check it, then save.");
    await act(async () => within(summary).getByRole("button", { name: kept }).click());
    // The group's first input takes focus: its price type.
    const price = screen.getByRole("group", { name: /^Price/ });
    expect(price).toContainElement(document.activeElement as HTMLElement);
    expect(document.activeElement).not.toBe(document.body);
    expect(screen.getByLabelText(PRICE)).toHaveValue("2199");
    expect(screen.getByLabelText(PRICE)).toHaveAccessibleDescription(
      expect.stringContaining("Changed elsewhere since you opened it – check it before saving."),
    );
    expect(screen.getByText(/^Saved now: /).textContent).toBe("Saved now: ₹2,299");
    await press("Use the saved version");
    expect(screen.getByLabelText(PRICE)).toHaveValue("2299");
    // E3-UX-B2: the button goes with the flag, so focus goes to the group's first input.
    expect(price).toContainElement(document.activeElement as HTMLElement);
    expect(said().textContent).toBe(line("Price", " now shows what's saved."));
    expect(screen.queryByText(/^Saved now:/)).toBeNull();
  });

  it("E3-UX4: the flags last until the next Save, even one refused", async () => {
    await saveAnswered({ status: "conflict" }, read(named("Their fan", { version: 6 })));
    expect(screen.getByText(/^Changed elsewhere since you opened it/)).toBeVisible();
    offers.updateOffer.mockResolvedValueOnce({ status: "refused", code: "something_else" });
    await press("Save changes");
    expect(screen.queryByText(/^Changed elsewhere since you opened it/)).toBeNull();
    expect(noButton("Use the saved version")).toBeNull();
  });

  it("a kept name is flagged with no 'Saved now' line: its input is the text", async () => {
    await saveAnswered({ status: "conflict" }, read(named("Their fan", { version: 6 })));
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
    expect(screen.getByText(/^Changed elsewhere since you opened it/)).toBeVisible();
    expect(screen.queryByText(/^Saved now:/)).toBeNull();
    await press("Use the saved version");
    expect(screen.getByLabelText(NAME)).toHaveValue("Their fan");
    expect(screen.getByLabelText(NAME)).toHaveFocus();
  });

  it("412 where their change is mine: it's landed, and the list says saved", async () => {
    await saveAnswered({ status: "conflict" }, read(named("My fan", { version: 6 })));
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
  });

  it("a lost PATCH found landed goes to the list, saved", async () => {
    await saveAnswered({ status: "offline" }, read(named("My fan", { version: 6 })));
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
  });

  it("a lost PATCH not landed: we couldn't tell, and my change is kept", async () => {
    await saveAnswered({ status: "unavailable" }, read(aFan({ version: 5 })));
    expect(screen.getByRole("group", { name: LOST })).toHaveFocus();
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
    expect(route.push).not.toHaveBeenCalled();
  });

  it("a re-read in another category reads that category, then rebases", async () => {
    const moved = aCategory({ id: "category-2", name: "Coolers" });
    detail.readOfferCategory.mockImplementation(async (id) => ({
      status: "found",
      value: id === "category-2" ? moved : fans,
    }));
    await saveAnswered(
      { status: "conflict" },
      read(aFan({ categoryId: "category-2", version: 6 })),
    );
    expect(detail.readOfferCategory).toHaveBeenLastCalledWith("category-2", "en");
    expect(screen.getByRole("group", { name: CHANGED })).toBeVisible();
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
  });

  it("a re-read of another offer, or none, reads as not found", async () => {
    await saveAnswered({ status: "conflict" }, read(aFan({ id: "offer-9" })));
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
  });

  it("a re-read answered signed-out offers sign-in", async () => {
    await saveAnswered({ status: "conflict" }, { status: "signed-out" });
    expect(screen.getByRole("link", { name: /Sign in/ })).toBeVisible();
  });
});

describe("the re-read had no answer: the page is held (E3-UX12)", () => {
  it("after a 412: nothing saved, Save locked, and Try again reads again", async () => {
    await saveAnswered({ status: "conflict" }, { status: "offline" });
    const held = screen.getByRole("alert");
    expect(held).toHaveFocus();
    expect(held.textContent).toMatch(/We couldn't load the latest version/);
    expect(held.textContent).toMatch(/nothing has been saved/);
    expect(button("Save changes")).toHaveAttribute("aria-disabled", "true");
    await press("Save changes");
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
    offers.readOffer.mockResolvedValue(read(priceAt(2299, { version: 6 })));
    await act(async () => within(held).getByRole("button", { name: "Try again" }).click());
    expect(screen.getByRole("group", { name: CHANGED })).toBeVisible();
    expect(button("Save changes")).not.toHaveAttribute("aria-disabled", "true");
  });

  it("after a lost answer it says the changes may be saved", async () => {
    await saveAnswered({ status: "offline" }, { status: "unavailable" });
    expect(screen.getByRole("alert").textContent).toMatch(/They may already be saved/);
  });

  it("a re-read still out locks the page and sends nothing more", async () => {
    const reread = later<OfferOutcome<ProviderOffer>>();
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockReturnValue(reread.promise);
    await type(NAME, "My fan");
    await press("Save changes");
    await press("Save changes");
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
    await act(async () => reread.settle(read(aFan({ version: 6 }))));
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
  });
});

describe("a lock found during an edit (S-105, E3-UX5 d)", () => {
  it.each([
    [
      "business_unmanaged",
      aFan({ version: 6 }),
      "Your business must be verified before this can be changed.",
    ],
    [
      "invalid_state_transition",
      aFan({ status: "SUSPENDED", version: 6 }),
      /^Our team suspended this/,
    ],
    // ST-081: the offer is as it was, so it is its business or branch that was suspended.
    ["invalid_state_transition", aFan({ version: 6 }), /^This can't be changed now\. Nothing/],
    ["category_directory_only", aFan({ version: 6 }), /^Its category no longer takes/],
  ])("%s: re-reads, locks, and moves focus to the reason", async (code, next, reason) => {
    if (code.startsWith("category"))
      detail.readOfferCategory
        .mockResolvedValueOnce({ status: "found", value: fans })
        .mockResolvedValue({
          status: "found",
          value: { ...fans, rules: { ...fans.rules, isDirectoryOnly: true } },
        });
    offers.confirmOffer.mockResolvedValue(wrote(aFan({ version: 7 })));
    await saveAnswered({ status: "refused", code }, read(next));
    // D-E8: a category refused at save is read again, as it may have closed since.
    const isCategory = code.startsWith("category");
    const categoryReads = isCategory ? 2 : 1;
    expect(detail.readOfferCategory).toHaveBeenCalledTimes(categoryReads);
    const note = screen.getByText(reason).closest("div")!;
    expect(note).toHaveFocus();
    if (code !== "invalid_state_transition")
      expect(within(note).getByText("Nothing was saved.")).toBeVisible();
    else expect(within(note).queryByText("Nothing was saved.")).toBeNull();
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(screen.queryByRole("button", { name: "Save changes" })).toBeNull();
    // E3-UX-B5: a closed category still confirms (D-E8); any other lock offers no "Still correct",
    // and sends nothing whatever is pressed (S-105).
    const stillCorrect = screen.queryByRole("button", { name: "Price still correct" });
    if (isCategory) expect(stillCorrect).not.toHaveAttribute("aria-disabled", "true");
    else expect(stillCorrect).toBeNull();
    for (const element of screen.queryAllByRole("button")) await act(async () => element.click());
    expect(offers.confirmOffer).toHaveBeenCalledTimes(isCategory ? 1 : 0);
    expect(offers.updateOffer).toHaveBeenCalledTimes(1);
  });

  it("a re-read found SUSPENDED after a 412 locks it too", async () => {
    await saveAnswered({ status: "conflict" }, read(aFan({ status: "SUSPENDED", version: 6 })));
    expect(screen.getByText(/^Our team suspended this/)).toBeVisible();
    expect(screen.queryByRole("textbox")).toBeNull();
  });
});

describe("leaving the page (E3-UX14)", () => {
  it("asks before changes are left, and says they'll be lost", async () => {
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    expect(probe.store!.isUnsaved).toBe(true);
    await press("Cancel");
    const sheet = screen.getByRole("dialog");
    expect(within(sheet).getByText("Your changes here will be lost.")).toBeVisible();
    await press("Keep editing");
    expect(screen.queryByRole("dialog")).toBeNull();
    await press("Cancel");
    await press("Leave");
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
    expect(probe.store!.isUnsaved).toBe(false);
  });

  it("leaves an untouched form without asking", async () => {
    await renderEdit(anOwner());
    await type(NAME, "My fan");
    await type(NAME, "Ceiling fan");
    expect(probe.store!.isUnsaved).toBe(false);
    await press("Cancel");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(route.push).toHaveBeenCalledWith(LIST_PATH);
  });
});

describe("the rebase's last cases", () => {
  it("a re-read answered after the page went does nothing", async () => {
    const reread = later<OfferOutcome<ProviderOffer>>();
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    const drawn = await renderEdit(anOwner());
    offers.readOffer.mockReturnValue(reread.promise);
    await type(NAME, "My fan");
    await press("Save changes");
    await drawn.leave();
    await act(async () => reread.settle(read(named("My fan", { version: 6 }))));
    expect(route.push).not.toHaveBeenCalled();
  });

  it("'Use the saved version' does nothing while a confirm is out", async () => {
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read(named("Their fan", { version: 6 })));
    await type(NAME, "My fan");
    await press("Save changes");
    const answer = later<OfferOutcome<Written>>();
    offers.confirmOffer.mockReturnValue(answer.promise);
    await press("Price still correct");
    expect(button("Use the saved version")).toHaveAttribute("aria-disabled", "true");
    await press("Use the saved version");
    expect(screen.getByLabelText(NAME)).toHaveValue("My fan");
    await act(async () => answer.settle({ status: "refused", code: "other" }));
  });
});

describe("a group that moved with no input to go to", () => {
  it("is named in the summary as text: a service's batches removed elsewhere", async () => {
    const batch = {
      days: ["MON"],
      startTime: "09:00",
      endTime: "10:00",
      ageGroup: null,
      level: null,
      note: null,
    };
    const yoga = aService({ id: "offer-1", categoryId: "category-yoga", batches: [batch] });
    offers.readOffer.mockResolvedValue(read(yoga));
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    offers.updateOffer.mockResolvedValueOnce({ status: "conflict" });
    await renderEdit(anOwner());
    offers.readOffer.mockResolvedValue(read({ ...yoga, batches: [], version: 6 }));
    await type(/^Name \(Required\)/, "My class");
    await press("Save changes");
    const summary = screen.getByRole("group", { name: CHANGED });
    const moved = within(summary).getByText(/: updated to what's saved now\.$/);
    expect(moved.tagName).toBe("LI");
  });
});
