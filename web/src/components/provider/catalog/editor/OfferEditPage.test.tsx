import { act, fireEvent, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { aService } from "../catalog-fixtures";
import { aDraftCreator, anOwner, later } from "../catalog-test-kit";
import { aFan, button, LIST_PATH, noButton, read, renderEdit, said } from "./edit-page-kit";
import { aCategory, aServiceCategory } from "./editor-fixtures";
import { press, probe, type } from "./editor-page-kit";

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const route = vi.hoisted(() => ({
  push: vi.fn<(href: string) => void>(),
  params: { branchId: "branch-1", offerId: "offer-1" },
}));
vi.mock("next/navigation", () => ({
  useParams: () => route.params,
  usePathname: () => `/provider/b/business-1/branches/branch-1/catalog/${route.params.offerId}`,
  useRouter: () => ({ push: route.push, replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams("title=Hidden"),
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

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  route.params = { branchId: "branch-1", offerId: "offer-1" };
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  detail.readOfferCategory.mockReset().mockResolvedValue({ status: "found", value: fans });
  offers.readOffer.mockReset().mockResolvedValue(read(aFan()));
  offers.updateOffer.mockReset();
  offers.confirmOffer.mockReset();
  offers.changeOfferStatus.mockReset();
});

/** Every request but the reads: none, for a page that may not write (S-105). */
const writes = () =>
  offers.updateOffer.mock.calls.length +
  offers.confirmOffer.mock.calls.length +
  offers.changeOfferStatus.mock.calls.length;

// ST-053 slice e3a, the edit page's gate, its reads and its read-only views (design §43.11 items
// 1 to 3 and 8; S-81, S-102, S-103, S-105, S-110; E3-UX5, E3-UX13).
describe("the edit page's gate and reads", () => {
  it("draws Edit {title}, the kind and category as text, and the form", async () => {
    await renderEdit(anOwner());
    expect(offers.readOffer).toHaveBeenCalledWith("offer-1", expect.anything());
    expect(detail.readOfferCategory).toHaveBeenCalledWith("category-1", "en");
    const title = screen.getByRole("heading", { level: 1 });
    expect(title.textContent).toBe("Edit Ceiling fan");
    expect(within(title).getByText("Ceiling fan").tagName).toBe("BDI");
    expect(screen.getByText("Kind: Product")).toBeVisible();
    // S-109: each name of the path in its own <bdi>.
    const path = screen.getByText(/^Category:/);
    expect([...path.querySelectorAll("bdi")].map((bdi) => bdi.textContent)).toEqual([
      "Home",
      "Fans",
    ]);
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveValue("Ceiling fan");
    expect(button("Save changes")).toBeVisible();
    // S-110: the page title names no offer and no SKU.
    expect(document.title).toBe(
      "Edit a product or service – " +
        `\u2068Jayanagar\u2069 – \u2068Meera Tailors\u2069 – ${BRAND_NAME}`,
    );
    expect(document.title).not.toMatch(/Ceiling|FAN-1200/);
  });

  it.each([
    ["another branch's", { branchId: "branch-2" }],
    ["another business's", { businessId: "business-2" }],
    ["another offer's", { id: "offer-9" }],
  ])("S-81, S-102: reads %s offer as not found, with no field drawn", async (_, overrides) => {
    offers.readOffer.mockResolvedValue(read(aFan(overrides)));
    await renderEdit(anOwner());
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
    expect(screen.queryByLabelText(/^Name/)).toBeNull();
    expect(screen.getByRole("link", { name: /^Back to \u2068Jayanagar\u2069$/ })).toHaveAttribute(
      "href",
      LIST_PATH,
    );
    expect(detail.readOfferCategory).not.toHaveBeenCalled();
  });

  it("reads a 404 as not found, and a failed read with Try again", async () => {
    offers.readOffer.mockResolvedValueOnce({ status: "not-found" });
    const drawn = await renderEdit(anOwner());
    expect(screen.getByRole("alert").textContent).toMatch(/wasn't found/);
    expect(noButton("Try again")).toBeNull();
    drawn.unmount();
    offers.readOffer.mockResolvedValueOnce({ status: "unavailable" });
    await renderEdit(anOwner());
    expect(screen.getByRole("alert").textContent).toMatch(/couldn't load this product/);
    await press("Try again");
    expect(screen.getByLabelText(/^Name \(Required\)/)).toBeVisible();
  });

  it("sends a signed-out reader to sign in", async () => {
    offers.readOffer.mockResolvedValue({ status: "signed-out" });
    await renderEdit(anOwner());
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  });

  it("waits for the branches and the offer, and refuses a branch not in the list", async () => {
    const branches = later<ProviderOutcome<BranchSummary[]>>();
    provider.readBusinessBranches.mockReturnValue(branches.promise);
    await renderEdit(anOwner());
    expect(offers.readOffer).not.toHaveBeenCalled();
    await act(async () =>
      branches.settle({ status: "found", value: [aBranch({ id: "branch-2" })] }),
    );
    expect(screen.getByText(/can't find this page/)).toBeVisible();
  });

  it("holds the form locked with Try again while its category is unread (D-E3-12)", async () => {
    detail.readOfferCategory.mockResolvedValueOnce({ status: "unavailable" });
    await renderEdit(anOwner());
    expect(screen.getByRole("alert").textContent).toMatch(/couldn't load this category/);
    expect(screen.queryByLabelText(/^Name/)).toBeNull();
    await press("Try again");
    expect(screen.getByLabelText(/^Name \(Required\)/)).toBeEnabled();
  });

  it("D-E3-7: keeps what was typed on a language change, locked while it reads", async () => {
    await renderEdit(anOwner());
    await type(/^Name \(Required\)/, "My fan");
    const kannada = later<OfferCategoryRead>();
    detail.readOfferCategory.mockReturnValueOnce(kannada.promise);
    await act(async () => probe.language!.choose("kn"));
    expect(button("ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ")).toHaveAttribute("aria-disabled", "true");
    await act(async () => kannada.settle({ status: "found", value: { ...fans, name: "ಫ್ಯಾನ್" } }));
    expect(screen.getByDisplayValue("My fan")).toBeEnabled();
    expect(offers.readOffer).toHaveBeenCalledTimes(1);
  });

  it("a category that fails in another language locks the form with Try again", async () => {
    await renderEdit(anOwner());
    detail.readOfferCategory.mockResolvedValueOnce({ status: "unavailable" });
    await act(async () => probe.language!.choose("kn"));
    expect(screen.getByLabelText(/^ಹೆಸರು/)).toBeDisabled();
    await press("ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ");
    expect(screen.getByLabelText(/^ಹೆಸರು/)).toBeEnabled();
  });

  it("S-103: another offer in the same tab starts a new editor", async () => {
    const drawn = await renderEdit(anOwner());
    await type(/^Name \(Required\)/, "Typed for offer 1");
    route.params = { branchId: "branch-1", offerId: "offer-2" };
    offers.readOffer.mockResolvedValue(read(aFan({ id: "offer-2", title: "Table fan" })));
    await drawn.again();
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveValue("Table fan");
    expect(screen.queryByDisplayValue("Typed for offer 1")).toBeNull();
  });
});

describe("the read-only views (D-E6, D-E8, S-105, E3-UX5)", () => {
  const nothingSent = async () => {
    for (const element of screen.queryAllByRole("button"))
      await act(async () => fireEvent.click(element));
    expect(writes()).toBe(0);
  };

  it("a SUSPENDED offer: the title alone, the reason, values as text and no input", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "SUSPENDED" })));
    await renderEdit(anOwner());
    expect(screen.getByRole("heading", { level: 1 }).textContent).toBe("Ceiling fan");
    expect(screen.getByText(/Suspended by our team/)).toBeVisible();
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(noButton("Save changes")).toBeNull();
    expect(noButton("Price still correct")).toBeNull();
    const price = screen.getByRole("group", { name: "Price" });
    expect(within(price).getByText("₹2,499")).toBeVisible();
    expect(screen.getByText("FAN-1200")).toBeVisible();
    // E3-UX-B10: the way out is with the reason, under the title, not after every group.
    const note = screen.getByText(/Suspended by our team/).closest("div")!;
    expect(
      within(note).getByRole("link", { name: /^Back to \u2068Jayanagar\u2069$/ }),
    ).toBeVisible();
    await nothingSent();
  });

  it("the owner of an unverified business: the list's notice, and nothing sent", async () => {
    await renderEdit(anOwner({ verificationStatus: "PENDING" }));
    expect(screen.getByText(/^Until your business is verified, you can only pause/)).toBeVisible();
    expect(screen.queryByRole("textbox")).toBeNull();
    await nothingSent();
  });

  it("a person with no catalog role sees it, and is told why", async () => {
    await renderEdit(anOwner({ roles: [] }));
    expect(screen.getByText(/your role doesn't let you change it/)).toBeVisible();
    await nothingSent();
  });

  it("a closed category: values as text, and its price still confirms (D-E8)", async () => {
    const directory = { ...fans, rules: { ...fans.rules, isDirectoryOnly: true } };
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: directory });
    offers.confirmOffer.mockResolvedValue({
      status: "found",
      value: { offer: aFan({ version: 6 }), isReplayed: false },
    });
    await renderEdit(anOwner());
    expect(screen.getByText(/no longer takes products or services/)).toBeVisible();
    expect(noButton("Save changes")).toBeNull();
    await press("Price still correct");
    expect(offers.confirmOffer).toHaveBeenCalledTimes(1);
    expect(offers.updateOffer).not.toHaveBeenCalled();
    expect(said().textContent).toMatch(/Price confirmed for/);
  });

  it("a category that is gone is read-only, with its values drawn", async () => {
    detail.readOfferCategory.mockResolvedValue({ status: "gone" });
    await renderEdit(anOwner());
    expect(screen.getByText(/no longer takes products or services/)).toBeVisible();
    expect(screen.getByText("Breeze")).toBeVisible();
    expect(screen.queryByText(/^Category:/)).not.toBeNull();
  });

  it("a service in a product category is read-only, its details drawn as text", async () => {
    offers.readOffer.mockResolvedValue(
      read(
        aService({
          id: "offer-1",
          categoryId: "category-1",
          description: "Neat",
          batches: [
            {
              days: ["MON", "WED"],
              startTime: "09:00",
              endTime: "10:00",
              ageGroup: null,
              level: null,
              note: null,
            },
          ],
        }),
      ),
    );
    await renderEdit(anOwner());
    const details = screen.getByRole("group", { name: "Service details" });
    expect(within(details).getByText("Neat")).toBeVisible();
    expect(within(details).getByText(/Monday, Wednesday · 09:00–10:00/)).toBeVisible();
    expect(within(details).getByRole("button", { name: "Details still correct" })).toBeVisible();
    expect(screen.getAllByText("Not given").length).toBeGreaterThan(0);
  });

  it("a draft's creator writes but can't publish: no Save and publish", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "DRAFT" })));
    await renderEdit(aDraftCreator());
    expect(button("Save changes")).toBeVisible();
    expect(noButton("Save and publish")).toBeNull();
    expect(
      screen.getByText(/once your business's ownership is verified|after verification/i),
    ).toBeVisible();
  });

  it("E3-UX-B12: a published offer doesn't say drafts publish after verification", async () => {
    await renderEdit(aDraftCreator());
    expect(button("Save changes")).toBeVisible();
    expect(
      screen.queryByText(/once your business's ownership is verified|after verification/i),
    ).toBeNull();
  });

  it("a service's own category: its details, batches and stamp in one fieldset", async () => {
    offers.readOffer.mockResolvedValue(
      read(aService({ id: "offer-1", categoryId: "category-yoga" })),
    );
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    await renderEdit(anOwner());
    const details = screen.getByRole("group", { name: "Service details" });
    expect(within(details).getByRole("group", { name: "Description" })).toBeVisible();
    expect(within(details).getByRole("group", { name: /Class batches/ })).toBeVisible();
    expect(within(details).getByText(/confirmed together/)).toBeVisible();
    expect(within(details).getByText(/Not recently confirmed/)).toBeVisible();
    // It has no brand and no detail that decides which service it is: nothing to ask (DEC-112).
    expect(screen.queryByRole("group", { name: "What makes it this service" })).toBeNull();
    expect(screen.queryByLabelText(/^Brand/)).toBeNull();
    expect(within(details).getByRole("button", { name: "Details still correct" })).toBeVisible();
    expect(within(details).queryByText(/^Saving confirms the service details/)).toBeNull();
  });

  it("E3-UX-B1: details no longer asked for go with any save, and the stamp says so", async () => {
    offers.readOffer.mockResolvedValue(
      read(aService({ id: "offer-1", categoryId: "category-yoga", attributes: { level: "NEW" } })),
    );
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: aServiceCategory() });
    await renderEdit(anOwner());
    const details = screen.getByRole("group", { name: "Service details" });
    expect(
      within(details).getByText("Saving confirms the service details as correct today."),
    ).toBeVisible();
    expect(within(details).queryByRole("button", { name: "Details still correct" })).toBeNull();
    expect(
      screen.getByText(
        "This category no longer asks for 1 detail saved here. It isn't shown, and saving " +
          "removes it.",
      ),
    ).toBeVisible();
  });
});

describe("what the form says beside the inputs", () => {
  it("a published offer of a branch customers can't see yet says so", async () => {
    provider.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ status: "DRAFT" })],
    });
    await renderEdit(anOwner());
    expect(screen.getByText(/^Customers can't see this branch yet/)).toBeVisible();
  });

  it("an ended offer says publishing shows it again", async () => {
    offers.readOffer.mockResolvedValue(read(aFan({ status: "EXPIRED" })));
    await renderEdit(anOwner());
    expect(screen.getByText(/^It has ended: customers don't see it/)).toBeVisible();
  });

  it("D-E3-1: what the category no longer takes is named once, and is cleared", async () => {
    detail.readOfferCategory.mockResolvedValue({
      status: "found",
      value: { ...fans, rules: { ...fans.rules, isStockTracked: false } },
    });
    await renderEdit(anOwner());
    expect(
      screen.getByText("Its category no longer takes these, so saving clears them: stock."),
    ).toBeVisible();
    expect(screen.queryByRole("group", { name: /^Stock/ })).toBeNull();
  });

  it("S-108: details the category no longer asks for are counted, not drawn", async () => {
    offers.readOffer.mockResolvedValue(
      read(aFan({ attributes: { fabric: "COTTON_SILK", sweep: 1200, colour: "WHITE" } })),
    );
    await renderEdit(anOwner());
    expect(screen.getByText(/^This category no longer asks for 1 detail saved here/)).toBeVisible();
    expect(screen.queryByDisplayValue("WHITE")).toBeNull();
  });

  it("a form submitted by Enter sends nothing: only the buttons save", async () => {
    await renderEdit(anOwner());
    await type(/^Name \(Required\)/, "My fan");
    const form = screen.getByLabelText<HTMLInputElement>(/^Name \(Required\)/).form!;
    const submitted = new Event("submit", { bubbles: true, cancelable: true });
    await act(async () => form.dispatchEvent(submitted));
    // The page keeps the browser from submitting it, and sends nothing itself.
    expect(submitted.defaultPrevented).toBe(true);
    expect(writes()).toBe(0);
  });

  it("a service in a category that takes no batches has no batches group", async () => {
    offers.readOffer.mockResolvedValue(
      read(aService({ id: "offer-1", categoryId: "category-yoga" })),
    );
    const yoga = aServiceCategory();
    detail.readOfferCategory.mockResolvedValue({
      status: "found",
      value: { ...yoga, rules: { ...yoga.rules, areBatchesAllowed: false } },
    });
    await renderEdit(anOwner());
    expect(screen.getByRole("group", { name: "Service details" })).toBeVisible();
    expect(screen.queryByRole("group", { name: /Class batches/ })).toBeNull();
  });
});

it("ST-081: a suspended business's offer is text, with the reason and no write", async () => {
  await renderEdit(anOwner({ operationalStatus: "SUSPENDED" }));
  expect(screen.getByText("It can't be changed while it is suspended.")).toBeVisible();
  noButton("Save changes");
  expect(screen.queryByRole("textbox")).toBeNull();
  expect(writes()).toBe(0);
});
