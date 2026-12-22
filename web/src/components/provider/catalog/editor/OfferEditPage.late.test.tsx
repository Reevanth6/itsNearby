import { act, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aFan, read, renderEdit } from "./edit-page-kit";
import { aCategory } from "./editor-fixtures";
import { press, probe } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch } from "../../fixtures";
import { anOwner, later } from "../catalog-test-kit";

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

// ST-053 slice e3a, the edit page's answers that come too late (S-103, D-E3-7) and its last
// words in Kannada and as dates (design §43.11 items 2 and 8).
describe("answers that come too late", () => {
  it("S-103: the first offer's answer, come after the route moved on, is dropped", async () => {
    const first = later<OfferOutcome<ProviderOffer>>();
    offers.readOffer.mockReturnValueOnce(first.promise);
    const drawn = await renderEdit(anOwner());
    route.params = { branchId: "branch-1", offerId: "offer-2" };
    offers.readOffer.mockResolvedValue(read(aFan({ id: "offer-2", title: "Table fan" })));
    await drawn.again();
    await act(async () => first.settle(read(aFan())));
    expect(screen.getByLabelText(/^Name \(Required\)/)).toHaveValue("Table fan");
  });

  it("D-E3-7: a category answer in the language left behind is dropped", async () => {
    const english = later<OfferCategoryRead>();
    detail.readOfferCategory.mockReturnValueOnce(english.promise);
    await renderEdit(anOwner());
    const kannada = { ...fans, path: ["ಮನೆ", "ಫ್ಯಾನ್"] };
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: kannada });
    await act(async () => probe.language!.choose("kn"));
    await act(async () => english.settle({ status: "found", value: fans }));
    const names = [...document.querySelectorAll(".offer-facts bdi, dl bdi, p bdi")].map(
      (bdi) => bdi.textContent,
    );
    expect(names).toContain("ಫ್ಯಾನ್");
    expect(names).not.toContain("Fans");
  });

  it("no one signed in: the offer's read answers signed-out, and sign-in is offered", async () => {
    auth.session = { status: "guest", user: null };
    offers.readOffer.mockResolvedValue({ status: "signed-out" });
    await renderEdit(anOwner());
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  });

  it("a branches read that fails offers Try again", async () => {
    provider.readBusinessBranches.mockResolvedValueOnce({ status: "unavailable" });
    await renderEdit(anOwner());
    expect(offers.readOffer).not.toHaveBeenCalled();
    await press("Try again");
    expect(screen.getByLabelText(/^Name \(Required\)/)).toBeVisible();
  });
});

describe("the last words", () => {
  it("the cleared line is in Kannada's words and list", async () => {
    auth.session = signedIn("kn");
    const untracked = { ...fans, rules: { ...fans.rules, isStockTracked: false } };
    detail.readOfferCategory.mockResolvedValue({ status: "found", value: untracked });
    await renderEdit(anOwner());
    expect(document.querySelector("p.notice")?.textContent).toMatch(/ಸ್ಟಾಕ್/);
  });

  it("a read-only offer's end date is drawn as a date", async () => {
    offers.readOffer.mockResolvedValue(
      read(aFan({ status: "SUSPENDED", validUntil: "2027-01-31T18:29:59Z" })),
    );
    await renderEdit(anOwner());
    expect(screen.getByText("31 January 2027")).toBeVisible();
  });
});
