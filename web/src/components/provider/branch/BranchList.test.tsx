import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BranchesPage from "@/app/(console)/provider/b/[businessId]/branches/page";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { BusinessWordsContext, GENERAL_WORDS } from "../business-words";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";

// ST-053 slice c1, SCR-WP-05 (design §12, §33.2; AC-c1, AC-c11): the business's branches.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1/branches" }));
const api = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => api);

function signedIn(preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

const MANAGER = aBusiness({ roles: ["BRANCH_MANAGER"], permissions: ["branch.profile.edit"] });

async function renderList(branches: BranchSummary[], business: ProviderBusiness = aBusiness()) {
  api.readBusinessBranches.mockResolvedValue({ status: "found", value: branches });
  return mount(business);
}

async function mount(business: ProviderBusiness = aBusiness(), words = GENERAL_WORDS) {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <BusinessContext.Provider
          value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
        >
          <BusinessWordsContext.Provider value={words}>
            <BranchesPage />
          </BusinessWordsContext.Provider>
        </BusinessContext.Provider>
      </ProviderLocaleProvider>,
    ),
  );
}

const cellsOf = (row: HTMLElement) =>
  within(row)
    .getAllByRole("cell")
    .map((cell) => cell.textContent);

beforeEach(() => {
  auth.session = signedIn();
  api.readBusinessBranches.mockReset();
});

describe("BranchList", () => {
  it("AC-c1: an owner sees each branch's status, type, place, verdict, live status", async () => {
    await renderList([
      aBranch(),
      aBranch({
        id: "b/2",
        name: "Koramangala",
        status: "DRAFT",
        locationType: "SERVICE_AREA_ONLY",
        localityName: null,
        publishBlockers: ["phone_missing"],
        liveStatus: { status: "BUSY", expiresAt: "2026-12-20T10:00:00Z", isCurrent: true },
      }),
      aBranch({
        id: "b-3",
        name: "Odd",
        status: "NEW_STATUS",
        locationType: "NEW_TYPE",
        liveStatus: { status: "NEW_LIVE", expiresAt: "2026-12-20T10:00:00Z", isCurrent: true },
      }),
      aBranch({
        id: "b-4",
        name: "Ended",
        liveStatus: { status: "BUSY", expiresAt: "2026-12-19T10:00:00Z", isCurrent: false },
      }),
    ]);
    expect(api.readBusinessBranches).toHaveBeenCalledWith("business-1", "en");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Branches");
    expect(document.title).toBe(`Branches – Meera Tailors – ${BRAND_NAME}`);
    expect(screen.getByRole("link", { name: "Add branch" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/new",
    );
    const headers = screen.getAllByRole("columnheader").map((header) => header.textContent);
    expect(headers).toEqual(["Branch", "Status", "Type", "Locality", "Publishing", "Live status"]);
    const [, first, second, third, fourth] = screen.getAllByRole("row");
    expect(cellsOf(first!)).toEqual([
      "Jayanagar",
      "Published",
      "Shop – customers visit",
      "Jayanagar",
      "Ready to publish",
      "Not set",
    ]);
    expect(cellsOf(second!)).toEqual([
      "Koramangala",
      "Draft – not published",
      "Service at the customer's place",
      "Not set",
      "Not ready to publish",
      "Busy",
    ]);
    expect(cellsOf(third!).slice(1, 3)).toEqual(["NEW_STATUS", "NEW_TYPE"]);
    expect(cellsOf(third!)[5]).toBe("NEW_LIVE");
    expect(cellsOf(fourth!)[5]).toBe("Not recently confirmed");
    expect(screen.getByRole("link", { name: "Koramangala" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/b%2F2",
    );
    // The narrow screens' cards name each cell by its column.
    expect(within(first!).getAllByRole("cell")[3]).toHaveAttribute("data-label", "Locality");
  });

  it("a PG's rows say what customers see of each address (BUG-054)", async () => {
    api.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch(), aBranch({ id: "b-2", locationType: "SERVICE_AREA_ONLY" })],
    });
    await mount(aBusiness(), { kind: "stay", isStay: true });

    const [header, ...rows] = screen.getAllByRole("row");
    expect(within(header!).getAllByRole("columnheader")[2]).toHaveTextContent("Customers see");
    expect(rows.map((row) => cellsOf(row)[2])).toEqual([
      "The address, with directions",
      "Only the area",
    ]);
    expect(within(rows[0]!).getAllByRole("cell")[2]).toHaveAttribute("data-label", "Customers see");
  });

  it("ST-053 e1: a catalog editor's rows open the catalog, never the branch (S-77)", async () => {
    const editor = aBusiness({ roles: ["CATALOG_EDITOR"], permissions: ["catalog.offer.edit"] });
    await renderList([aBranch()], editor);
    expect(screen.getByRole("link", { name: "Jayanagar" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog",
    );
  });

  it("ST-053 e1: a branch manager's rows open the branch's page", async () => {
    await renderList([aBranch()], MANAGER);
    expect(screen.getByRole("link", { name: "Jayanagar" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1",
    );
  });

  it("AC-c1: a branch manager sees no Add branch, and says when they manage none", async () => {
    await renderList([], MANAGER);
    expect(screen.queryByRole("link", { name: "Add branch" })).toBeNull();
    expect(screen.getByText("You don't manage any branch of this business yet.")).toBeVisible();
  });

  it("drops an answer that comes after the page went", async () => {
    let answer: (outcome: ProviderOutcome<BranchSummary[]>) => void = () => {};
    api.readBusinessBranches.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    const view = await mount();
    view.unmount();
    await act(async () => answer({ status: "found", value: [aBranch()] }));
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("drops the last business's late answer after a switch", async () => {
    const answers: Record<string, (outcome: ProviderOutcome<BranchSummary[]>) => void> = {};
    api.readBusinessBranches.mockImplementation(
      (id) => new Promise((resolve) => (answers[id] = resolve)),
    );
    const view = await mount();
    const other = aBusiness({ id: "business-2" });
    await act(async () =>
      view.rerender(
        <ProviderLocaleProvider>
          <BusinessContext.Provider
            value={{ business: other, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
          >
            <BranchesPage />
          </BusinessContext.Provider>
        </ProviderLocaleProvider>,
      ),
    );
    await act(async () =>
      answers["business-2"]!({ status: "found", value: [aBranch({ name: "Two" })] }),
    );
    await act(async () =>
      answers["business-1"]!({ status: "found", value: [aBranch({ name: "One" })] }),
    );
    expect(screen.getByRole("link", { name: "Two" })).toBeVisible();
    expect(screen.queryByRole("link", { name: "One" })).toBeNull();
  });

  it("asks an owner with no branches to add the first", async () => {
    await renderList([]);
    expect(
      screen.getByText("No branches yet. Add your first branch so customers can find you."),
    ).toBeVisible();
  });

  it("AC-c11: names branches in Kannada on a Kannada page, marked as Kannada", async () => {
    auth.session = signedIn("kn");
    await renderList([aBranch({ nameKn: "ಜಯನಗರ" }), aBranch({ id: "b-2", name: "Only English" })]);
    expect(api.readBusinessBranches).toHaveBeenCalledWith("business-1", "kn");
    expect(screen.getByRole("link", { name: "ಜಯನಗರ" })).toHaveAttribute("lang", "kn");
    expect(screen.getByRole("link", { name: "Only English" })).not.toHaveAttribute("lang");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("ಶಾಖೆಗಳು");
  });

  it("waits, then says why the list can't be shown, and reads it again on a retry", async () => {
    let answer: (outcome: ProviderOutcome<BranchSummary[]>) => void = () => {};
    api.readBusinessBranches.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    await mount();
    expect(document.querySelector('[aria-busy="true"]')).not.toBeNull();
    await act(async () => answer({ status: "unavailable" }));
    expect(screen.getByText("We couldn't load this. Try again.")).toBeVisible();
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(api.readBusinessBranches).toHaveBeenCalledTimes(2);
  });
});

it("offers no new branch while the business is suspended (ST-081, J04)", async () => {
  await renderList([aBranch()], aBusiness({ operationalStatus: "SUSPENDED" }));
  expect(screen.queryByRole("link", { name: "Add branch" })).toBeNull();
  expect(screen.getByRole("table")).toBeVisible();
});
