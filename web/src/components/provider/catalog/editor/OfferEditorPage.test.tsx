import { act, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferCategoryRead } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { fansCategory, fillFans, press, probe, renderNew, savedOffer } from "./editor-page-kit";
import { signedIn } from "../../branch/branch-test-kit";
import { aBranch, aBusiness } from "../../fixtures";
import { aDraftCreator, anEditor, anOwner } from "../catalog-test-kit";

// ST-053 slice e2, SCR-WP-10's gate and who may do what (design §41.10 "Who may do what", D-E2-1,
// S-77): API-40.6b's list and API-40.4's business, never 40.7 or the schedule; the buttons by
// the API's own rules (BUG-020, BUG-021).

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const route = vi.hoisted(() => ({ push: vi.fn<(href: string) => void>() }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog/new",
  useRouter: () => ({ push: route.push, replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams("categoryId=category-9&title=Hidden"),
}));
const provider = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  readBranch: vi.fn(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => provider);
const taxonomy = vi.hoisted(() => ({
  getCategories: vi.fn<(lang: string, filter?: CategoryFilter) => Promise<Lookup<Category[]>>>(),
  getClusters: vi.fn<() => Promise<Lookup<Cluster[]>>>(),
  MAX_CATEGORY_QUERY_LENGTH: 60,
}));
vi.mock("@/lib/api", () => taxonomy);
const facts = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => facts);
const detail = vi.hoisted(() => ({
  readOfferCategory: vi.fn<(id: string, locale: string) => Promise<OfferCategoryRead>>(),
}));
vi.mock("@/lib/offer-category", () => detail);
const offers = vi.hoisted(() => ({
  createOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  createOffer: offers.createOffer,
}));

beforeEach(() => {
  auth.session = signedIn();
  route.push.mockReset();
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch()] });
  provider.readBranch.mockReset();
  taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [] });
  taxonomy.getClusters.mockReset().mockResolvedValue({ status: "found", value: [] });
  facts.readCategoryFacts
    .mockReset()
    .mockResolvedValue({ status: "found", name: "Fans", takesOffers: true, kind: "general" });
  detail.readOfferCategory.mockReset().mockResolvedValue({ status: "found", value: fansCategory });
  offers.createOffer.mockReset().mockResolvedValue(savedOffer());
});

describe("OfferEditorPage's gate", () => {
  it("waits for the branches, then opens the form for an owner", async () => {
    let answer: (value: ProviderOutcome<BranchSummary[]>) => void = () => undefined;
    provider.readBusinessBranches.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await renderNew(anOwner());
    expect(screen.queryByRole("heading", { name: "Add a product or service" })).toBeNull();
    await act(async () => answer({ status: "found", value: [aBranch()] }));
    expect(
      screen.getByRole("heading", { level: 1, name: "Add a product or service" }),
    ).toBeVisible();
    expect(document.title).toBe(
      "Add a product or service – " +
        `\u2068Jayanagar\u2069 – \u2068Meera Tailors\u2069 – ${BRAND_NAME}`,
    );
  });

  it("says a branch not in the business's list is not found", async () => {
    provider.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ id: "other" })],
    });
    await renderNew(anOwner());
    expect(screen.queryByRole("heading", { name: "Add a product or service" })).toBeNull();
  });

  it("says why the branches couldn't be read", async () => {
    provider.readBusinessBranches.mockResolvedValue({ status: "unavailable" });
    await renderNew(anOwner());
    expect(screen.queryByRole("button", { name: "Save as draft" })).toBeNull();
  });

  it.each([
    [
      "has no catalog role",
      aBusiness({ roles: ["SUPPORT_VIEWER"] }),
      /can see this branch's products/,
    ],
    [
      "isn't verified",
      anOwner({ verificationStatus: "PENDING" }),
      /Until your business is verified/,
    ],
    [
      "is suspended",
      anOwner({ operationalStatus: "SUSPENDED" }),
      /can't be changed while it is suspended/,
    ],
    ["isn't managed", anOwner({ managementStatus: "UNMANAGED" }), /isn't managed by its owner/],
  ])("says so when the business %s, with the way back", async (_, business, words) => {
    await renderNew(business);
    expect(screen.getByRole("alert").textContent).toMatch(words);
    expect(screen.getByRole("link", { name: "Back to \u2068Jayanagar\u2069" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog",
    );
    expect(screen.queryByRole("button", { name: "Save as draft" })).toBeNull();
  });

  it("reads neither 40.7 nor the query, for an owner and an editor (S-77, S-93)", async () => {
    for (const business of [anOwner(), anEditor()]) {
      await renderNew(business);
      expect(provider.readBranch).not.toHaveBeenCalled();
      expect(detail.readOfferCategory).not.toHaveBeenCalled();
      expect(screen.queryByText(/Hidden/)).toBeNull();
    }
  });
});

describe("who may do what (D-E2-1, BUG-020, BUG-021)", () => {
  it("offers an owner and a catalog editor both saves", async () => {
    for (const business of [anOwner(), anEditor()]) {
      const { unmount } = await renderNew(business);
      expect(screen.getByRole("button", { name: "Save as draft" })).toBeVisible();
      expect(screen.getByRole("button", { name: "Save and publish" })).toBeVisible();
      expect(screen.queryByText(/ownership is verified/)).toBeNull();
      unmount();
    }
  });

  it("offers a draft's creator a draft only, and says when it can be published", async () => {
    await renderNew(aDraftCreator());
    expect(screen.getByRole("button", { name: "Save as draft" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Save and publish" })).toBeNull();
    expect(screen.getByText(/Drafts can be published once/)).toBeVisible();
  });

  it("leaves a draft creator's notice saying the draft waits for verification", async () => {
    offers.createOffer.mockResolvedValue(savedOffer({ status: "DRAFT" }));
    await renderNew(aDraftCreator());
    await fillFans();
    await press("Save as draft");
    expect(
      probe.store?.takeSaved({ userId: "user-1", businessId: "business-1", branchId: "branch-1" }),
    ).toMatchObject({ outcome: "draftCreator", category: { id: "category-1", name: "Fans" } });
  });
});
