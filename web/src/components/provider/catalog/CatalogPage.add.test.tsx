import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferOutcome, OfferPage, ProviderOffer } from "@/lib/offers-api";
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
  type CreatedNotice,
  type EditedNotice,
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
const api = vi.hoisted(() => ({
  readOffers: vi.fn<() => Promise<OfferOutcome<OfferPage>>>(),
  changeOfferStatus: vi.fn<() => Promise<OfferOutcome<ProviderOffer>>>(),
}));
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
const saved = (overrides: Partial<CreatedNotice> = {}): CreatedNotice => ({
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

  it("BUG-058: goes once a row is written to; Add another stays", async () => {
    const draft = anOffer({ status: "DRAFT", publishedAt: null });
    api.readOffers.mockResolvedValue(aPage([draft]));
    api.changeOfferStatus.mockResolvedValue({ status: "found", value: anOffer({ version: 6 }) });
    await renderList(anOwner(), saved());
    expect(savedLine()).toHaveTextContent(/^Saved .* as a draft/);

    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Publish" })));

    expect(document.querySelector(".catalog-status")).toHaveTextContent(/is published/);
    expect(savedLine()).toBeEmptyDOMElement();
    expect(screen.getByRole("button", { name: "Add another in Fans" })).toBeVisible();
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

// ST-053 slice e3a (E3-UX1, E3-UX15): an edit's notice, by the status saved and what it confirmed.
describe("an edit's notice", () => {
  const edited = (overrides: Partial<EditedNotice> = {}): EditedNotice => ({
    scope: SCOPE,
    title: { text: "Usha ceiling fan", lang: undefined },
    outcome: "edited",
    status: "PUBLISHED",
    isPublished: false,
    confirmed: [],
    ...overrides,
  });
  // Titled draws the name in its own <bdi> (S-87).
  const fan = "Usha ceiling fan";

  it.each([
    ["PUBLISHED", false, `Saved your changes to ${fan}. Customers see them shortly.`],
    ["DRAFT", false, `Saved your changes to ${fan}. It's still a draft – customers don't see it.`],
    ["PAUSED", false, `Saved your changes to ${fan}. It's still paused – customers don't see it.`],
    [
      "EXPIRED",
      false,
      `Saved your changes to ${fan}. It has ended, so customers still don't see it – publish it ` +
        "to show it again.",
    ],
    ["SUSPENDED", false, `Saved your changes to ${fan}.`],
    ["PUBLISHED", true, `Saved your changes to ${fan}, and it's published.`],
  ] as const)(
    "words a save that left it %s (published now: %s)",
    async (status, isPublished, words) => {
      await renderList(anOwner(), edited({ status, isPublished }));
      expect(savedLine().textContent).toBe(words);
      expect(screen.queryByRole("button", { name: /Add another/ })).toBeNull();
    },
  );

  it("names what the visit confirmed, as a list", async () => {
    await renderList(anOwner(), edited({ confirmed: ["price", "stock"] }));
    expect(savedLine().textContent).toBe(
      `Saved your changes to ${fan}. Customers see them shortly. Confirmed as correct today: ` +
        "price and stock.",
    );
  });

  it("joins what was confirmed with Kannada's list words", async () => {
    auth.session = signedIn("kn");
    await renderList(anOwner(), edited({ confirmed: ["price", "stock"] }));
    const joined = new Intl.ListFormat("kn-IN", { type: "conjunction" }).format(["ಬೆಲೆ", "ಸ್ಟಾಕ್"]);
    expect(savedLine().textContent).toContain(joined);
  });
});

// ST-053 slice e3a (E-UX5, E3-UX7a): each row's title opens its editor.
describe("the way to edit", () => {
  it("links each title to its editor, around the name's own <bdi>", async () => {
    api.readOffers.mockResolvedValue(
      aPage([anOffer({ id: "offer/1", titleKn: "ಫ್ಯಾನ್", title: "Ceiling fan" })]),
    );
    await renderList(anEditor());
    const link = screen.getByRole("link", { name: "Ceiling fan" });
    expect(link).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog/offer%2F1",
    );
    expect(link.firstElementChild?.tagName).toBe("BDI");
    expect(link.textContent).toBe("Ceiling fan");
  });
});

// ST-053 slice e3b (D-E3-9, E3-UX7, S-104): "Change price" on every row that can be changed, and
// "Renew" on an ended one, each named by its row's title and leaving where the editor starts.
describe("Change price and Renew", () => {
  const EDIT = "/provider/b/business-1/branches/branch-1/catalog/offer-1";
  const ended = () =>
    anOffer({ id: "offer-1", status: "EXPIRED", validUntil: "2026-12-01T18:29:59Z" });

  it("Change price opens the editor at the price, named by its row", async () => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ id: "offer-1", title: "Ceiling fan" })]));
    await renderList(anEditor());
    const link = screen.getByRole("link", { name: "Change price" });
    expect(link).toHaveAttribute("href", EDIT);
    expect(link).toHaveAccessibleDescription("Ceiling fan");
    expect(screen.queryByRole("link", { name: "Renew" })).toBeNull();
    fireEvent.click(link);
    expect(seen.store!.takeFocus(SCOPE, "offer-1")).toBe("price");
  });

  it.each([
    ["Ctrl", { ctrlKey: true }],
    ["Cmd", { metaKey: true }],
    ["Shift", { shiftKey: true }],
    ["Alt", { altKey: true }],
    ["a middle", { button: 1 }],
  ])("S-116: a %s click, which opens another tab, leaves nothing here", async (_name, how) => {
    api.readOffers.mockResolvedValue(aPage([anOffer({ id: "offer-1" })]));
    await renderList(anOwner());
    fireEvent.click(screen.getByRole("link", { name: "Change price" }), how);
    expect(seen.store!.peekFocus(SCOPE, "offer-1")).toBeNull();
  });

  it("Renew opens an ended offer's editor at its steps", async () => {
    api.readOffers.mockResolvedValue(aPage([ended()]));
    await renderList(anOwner());
    const link = screen.getByRole("link", { name: "Renew" });
    expect(link).toHaveAttribute("href", EDIT);
    fireEvent.click(link);
    expect(seen.store!.takeFocus(SCOPE, "offer-1")).toBe("renew");
    expect(screen.getByRole("link", { name: "Change price" })).toBeVisible();
  });

  it.each([
    ["someone who can only look", anOwner({ roles: ["VIEWER"] }), ended()],
    ["a suspended offer", anOwner(), anOffer({ status: "SUSPENDED" })],
  ])("shows neither to %s", async (_name, business, offer) => {
    api.readOffers.mockResolvedValue(aPage([offer]));
    await renderList(business);
    expect(screen.queryByRole("link", { name: "Change price" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Renew" })).toBeNull();
  });

  it("shows neither in a category that takes none", async () => {
    taxonomy.readCategoryFacts.mockResolvedValue({
      status: "found",
      name: "Pets",
      takesOffers: false,
      kind: "general",
    });
    api.readOffers.mockResolvedValue(aPage([ended()]));
    await renderList(anOwner());
    expect(screen.queryByRole("link", { name: "Change price" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Renew" })).toBeNull();
  });
});
