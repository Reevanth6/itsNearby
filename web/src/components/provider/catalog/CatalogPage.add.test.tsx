import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferOutcome, OfferPage } from "@/lib/offers-api";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { signedIn } from "../branch/branch-test-kit";
import { aBranch } from "../fixtures";
import { anOffer, NOW } from "./catalog-fixtures";
import { aDraftCreator, anEditor, anOwner, aPage, fans, frame } from "./catalog-test-kit";
import {
  OfferNoticeProvider,
  useOfferNotice,
  type NoticeScope,
  type OfferNoticeStore,
  type SavedNotice,
} from "./offer-notice";

// ST-053 slice e2, the list's way to the editor and back (design §41.10 "The list", "The notice
// and the way back"; E2-UX6, E2-UX7, E2-UX14; S-91 to S-93): "Add" for those who may create, and
// the editor's notice once, with "Add another in {category}" through the shell's store.

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const route = vi.hoisted(() => ({ push: vi.fn<(href: string) => void>(), query: "" }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/catalog",
  useRouter: () => ({ push: route.push, replace: vi.fn() }),
  useSearchParams: () => new URLSearchParams(route.query),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({ readOffers: vi.fn<() => Promise<OfferOutcome<OfferPage>>>() }));
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  ...api,
}));
const taxonomy = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => taxonomy);

const SCOPE: NoticeScope = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };
const NEW_PATH = "/provider/b/business-1/branches/branch-1/catalog/new";
const saved = (overrides: Partial<SavedNotice> = {}): SavedNotice => ({
  scope: SCOPE,
  title: { text: "Usha ceiling fan", lang: undefined },
  outcome: "draft",
  category: { id: "category-1", name: "Fans" },
  ...overrides,
});

const seen: { store: OfferNoticeStore | null } = { store: null };

/** The notice's status region: there before any notice, so its words are announced. */
const savedLine = () => document.querySelector<HTMLElement>(".offer-saved [role=status]")!;

/** The list inside the shell's store for "user-1", with what the editor left before it opened. */
async function renderList(business: ProviderBusiness, left?: SavedNotice) {
  const { default: Route } =
    await import("@/app/(console)/provider/b/[businessId]/branches/[branchId]/catalog/page");
  function Seeded() {
    const store = useOfferNotice();
    seen.store = store;
    useState(() => left !== undefined && store.putSaved(left));
    return null;
  }
  return act(async () =>
    render(
      frame(
        business,
        <OfferNoticeProvider userId="user-1">
          <Seeded />
          <Route />
        </OfferNoticeProvider>,
      ),
    ),
  );
}

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(NOW);
  auth.session = signedIn();
  route.push.mockReset();
  route.query = "";
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readOffers.mockReset().mockResolvedValue(aPage([anOffer()]));
  taxonomy.readCategoryFacts.mockReset().mockResolvedValue(fans);
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

describe("the way to the editor (E2-UX14)", () => {
  it("shows Add above a list with rows to those who may create", async () => {
    await renderList(anOwner());
    expect(screen.getByRole("link", { name: "Add a product or service" })).toHaveAttribute(
      "href",
      NEW_PATH,
    );
  });

  it("puts Add your first under an empty list", async () => {
    api.readOffers.mockResolvedValue(aPage([]));
    await renderList(anOwner());
    expect(screen.getByText("No products or services here yet.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Add your first product or service" })).toHaveAttribute(
      "href",
      NEW_PATH,
    );
    expect(screen.queryByRole("link", { name: "Add a product or service" })).toBeNull();
  });

  it("keeps Add, a 48px target, above a filtered list that finds nothing (B18)", async () => {
    route.query = "status=DRAFT";
    api.readOffers.mockResolvedValue(aPage([]));
    await renderList(anOwner());
    expect(screen.getByText("Nothing here matches these filters.")).toBeVisible();
    const add = screen.getByRole("link", { name: "Add a product or service" });
    expect(add).toHaveAttribute("href", NEW_PATH);
    expect(add.parentElement).toHaveClass("catalog-add");
  });

  it("shows no Add to a catalog editor of a business nobody manages", async () => {
    await renderList({ ...anEditor(), managementStatus: "UNMANAGED" });
    expect(screen.queryByRole("link", { name: /^Add / })).toBeNull();
  });

  it("shows Add to the creator of a business nobody manages yet, for drafts", async () => {
    await renderList(aDraftCreator());
    expect(screen.getByRole("link", { name: "Add a product or service" })).toBeVisible();
  });
});

describe("the editor's notice (S-91 to S-93)", () => {
  it("says what was saved once, and Add another starts the editor in its category", async () => {
    await renderList(anOwner(), saved());
    expect(savedLine().textContent).toContain("Saved Usha ceiling fan as a draft");
    // S-87, S-91: each name is the whole text of its own <bdi>.
    const names = [...document.querySelectorAll(".offer-saved bdi")].map((bdi) => bdi.textContent);
    expect(names).toEqual(["Usha ceiling fan", "Fans"]);
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: /Add another in Fans/ })),
    );
    expect(route.push).toHaveBeenCalledWith(NEW_PATH);
    expect(seen.store?.takeStart(SCOPE)).toBe("category-1");
    cleanup();
    await renderList(anOwner());
    expect(savedLine().textContent).toBe("");
  });

  it.each([
    ["published", "Usha ceiling fan is published."],
    ["draftCreator", "Saved Usha ceiling fan as a draft"],
  ] as const)("words a %s save", async (outcome, words) => {
    await renderList(anOwner(), saved({ outcome }));
    expect(savedLine().textContent).toContain(words);
  });

  it("shows no notice left for another branch", async () => {
    await renderList(anOwner(), saved({ scope: { ...SCOPE, branchId: "branch-2" } }));
    expect(savedLine().textContent).toBe("");
  });

  it("shows no notice to a page whose person has signed out", async () => {
    auth.session = { status: "guest", user: null };
    await renderList(anOwner(), saved());
    expect(savedLine().textContent).toBe("");
  });
});
