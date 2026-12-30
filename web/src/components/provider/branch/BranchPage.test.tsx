import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type {
  AddressQuestion,
  BranchChanges,
  BranchOutcome,
  GeocodedAddress,
  ProviderBranch,
} from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import type { ShopFixOutcome } from "@/lib/shop-fix";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { click, fixedAt, found, PERSON, section, signedIn, type } from "./branch-test-kit";

// ST-053 slice c1, SCR-WP-06 (design §33.3, §33.10; AC-c2, AC-c3, AC-c4, AC-c10, AC-c11;
// architect m1, m6, m7, M4; security S-56, S-57): a branch's page and name. Its location and
// private address are in BranchPage.location.test.tsx.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ params: { branchId: "branch-1" }, push: vi.fn() }));
vi.mock("next/navigation", () => ({
  useParams: () => route.params,
  usePathname: () => "/provider/b/business-1/branches/branch-1",
  useRouter: () => ({ push: route.push }),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({
  readBranch: vi.fn<(id: string, guard: CallGuard) => Promise<BranchOutcome<ProviderBranch>>>(),
  updateBranch:
    vi.fn<
      (
        branch: { id: string; version: number },
        changes: BranchChanges,
        guard: CallGuard,
      ) => Promise<BranchOutcome<ProviderBranch>>
    >(),
  lookUpAddress:
    vi.fn<
      (question: AddressQuestion, guard: CallGuard) => Promise<BranchOutcome<GeocodedAddress>>
    >(),
}));
// The preview reads on its own (BranchPage.preview.test.tsx); here it never answers.
vi.mock("@/lib/branch-preview-api", () => ({ readPreview: () => new Promise(() => {}) }));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
}));
const gps = vi.hoisted(() => ({ takeShopFix: vi.fn<() => Promise<ShopFixOutcome>>() }));
vi.mock("@/lib/shop-fix", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/shop-fix")>()),
  ...gps,
}));
vi.mock("@/components/location/LocalitySearch", () => ({
  LocalitySearch: (props: { onChoose: (choice: unknown) => void }) => (
    <button
      type="button"
      onClick={() =>
        props.onChoose({ source: "LOCALITY", localityId: "loc-2", label: "Koramangala" })
      }
    >
      Choose Koramangala
    </button>
  ),
}));

const page = (business = aBusiness()) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BranchDetailsPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(
  branch: ProviderBranch | BranchOutcome<ProviderBranch> = aProviderBranch(),
  business = aBusiness(),
) {
  api.readBranch.mockResolvedValue(
    "status" in branch && !("id" in branch) ? branch : found(branch as ProviderBranch),
  );
  return act(async () => render(page(business)));
}

const fixed = (accuracyM: number) => fixedAt(12.931_234_5, 77.581_234_5, accuracyM);

beforeEach(() => {
  auth.session = signedIn();
  route.params = { branchId: "branch-1" };
  route.push.mockReset();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readBranch.mockReset();
  api.updateBranch
    .mockReset()
    .mockImplementation(async (branch) => found(aProviderBranch({ version: branch.version + 1 })));
  api.lookUpAddress.mockReset();
  gps.takeShopFix.mockReset();
});

describe("the branch page", () => {
  it("S-56: reads the branch for its person, and shows its sections", async () => {
    await renderPage();
    expect(api.readBranch).toHaveBeenCalledWith("branch-1", PERSON);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Jayanagar");
    expect(document.title).toBe(`Jayanagar – Meera Tailors – ${BRAND_NAME}`);
    expect(screen.getByRole("link", { name: "All branches" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches",
    );
    const headings = screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent);
    // A shop serves no areas (API-40.8 refuses them); c2's sections follow c1's.
    expect(headings).toEqual([
      "Name",
      "Type",
      "Location",
      "Contacts",
      "Before you publish",
      "What customers will see",
      "Hide or archive",
    ]);
    expect(within(section("Type")).getByText("Shop – customers visit")).toBeVisible();
    // A shop has no private address (S-58).
    expect(screen.queryByText("Private – never shown to customers")).toBeNull();
  });

  it("ST-053 d: links to the branch's hours and its live status", async () => {
    await renderPage();
    const more = screen.getByRole("navigation", { name: "This branch's hours and status" });
    const base = "/provider/b/business-1/branches/branch-1";
    expect(within(more).getByRole("link", { name: "Hours and holidays" })).toHaveAttribute(
      "href",
      `${base}/hours`,
    );
    expect(within(more).getByRole("link", { name: "Live status" })).toHaveAttribute(
      "href",
      `${base}/status`,
    );
    expect(within(more).getByRole("link", { name: "Products and services" })).toHaveAttribute(
      "href",
      `${base}/catalog`,
    );
  });

  it("ST-053 e1: a branch it can't open but the list holds offers its catalog (S-77)", async () => {
    await renderPage({ status: "not-found" });
    expect(
      screen.getByRole("link", { name: "Manage this branch's products and services" }),
    ).toHaveAttribute("href", "/provider/b/business-1/branches/branch-1/catalog");
    // UX review 21: what the person can do there, not "not found" above it.
    expect(screen.getByText(/^You can manage this branch's products and services/)).toBeVisible();
    expect(screen.queryByText(/We can't find this page/)).toBeNull();
  });

  describe("ST-053 e1, a catalog editor (S-86)", () => {
    const editor = aBusiness({ roles: ["CATALOG_EDITOR"], permissions: [] });

    it("never reads 40.7, and offers the listed branch's catalog", async () => {
      await renderPage(aProviderBranch(), editor);
      expect(api.readBranch).not.toHaveBeenCalled();
      expect(
        screen.getByRole("link", { name: "Manage this branch's products and services" }),
      ).toHaveAttribute("href", "/provider/b/business-1/branches/branch-1/catalog");
    });

    it("says a branch the list doesn't hold is not found", async () => {
      list.readBusinessBranches.mockResolvedValue({ status: "found", value: [] });
      await renderPage(aProviderBranch(), editor);
      expect(screen.getByText(/We can't find this page/)).toBeVisible();
      expect(api.readBranch).not.toHaveBeenCalled();
    });

    it("says a list it couldn't read, and waits for one on its way", async () => {
      list.readBusinessBranches.mockResolvedValue({ status: "unavailable" });
      const { unmount } = await renderPage(aProviderBranch(), editor);
      expect(screen.getByRole("button", { name: "Try again" })).toBeVisible();
      expect(screen.queryByText(/We can't find this page/)).toBeNull();
      unmount();
      list.readBusinessBranches.mockReturnValue(new Promise(() => {}));
      await renderPage(aProviderBranch(), editor);
      expect(document.querySelector('[aria-busy="true"]')).not.toBeNull();
    });
  });

  it("ST-053 e1: a branch neither it nor the list holds offers no catalog", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ id: "b2" })],
    });
    await renderPage({ status: "not-found" });
    expect(screen.queryByRole("link", { name: /products and services/ })).toBeNull();
  });

  it("ST-053 e1: offers no catalog while it can't read the list", async () => {
    list.readBusinessBranches.mockResolvedValue({ status: "unavailable" });
    await renderPage({ status: "not-found" });
    expect(screen.queryByRole("link", { name: /products and services/ })).toBeNull();
  });

  it("S-57: a branch of another business is not found under this one", async () => {
    list.readBusinessBranches.mockResolvedValue({ status: "found", value: [] });
    await renderPage(aProviderBranch({ businessId: "business-2" }));
    expect(
      screen.getByText("We can't find this page, or you don't have access to it."),
    ).toBeVisible();
    expect(screen.queryByRole("heading", { level: 1 })).toBeNull();
  });

  it("says why a branch can't be shown, and reads it again", async () => {
    await renderPage({ status: "unavailable" });
    expect(screen.getByText("We couldn't load this. Try again.")).toBeVisible();
    api.readBranch.mockResolvedValue(found(aProviderBranch()));
    await click("Try again");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Jayanagar");
  });

  it("reads nothing for nobody signed in", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(api.readBranch).not.toHaveBeenCalled();
  });

  it("m6: drops the last branch's late answer after a switch", async () => {
    const answers: Record<string, (outcome: BranchOutcome<ProviderBranch>) => void> = {};
    api.readBranch.mockImplementation((id) => new Promise((resolve) => (answers[id] = resolve)));
    const view = await act(async () => render(page()));
    route.params = { branchId: "branch-2" };
    await act(async () => view.rerender(page()));
    await act(async () =>
      answers["branch-2"]!(found(aProviderBranch({ id: "branch-2", name: "Two" }))),
    );
    await act(async () => answers["branch-1"]!(found(aProviderBranch({ name: "One" }))));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Two");
  });

  it("moves to another of the caller's branches on Open only", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ id: "branch-1" }), aBranch({ id: "b/2", name: "Two", nameKn: "ಎರಡು" })],
    });
    await renderPage();
    const select = screen.getByLabelText("Choose a branch");
    await click("Open");
    expect(route.push).not.toHaveBeenCalled();
    fireEvent.change(select, { target: { value: "b/2" } });
    expect(route.push).not.toHaveBeenCalled();
    await click("Open");
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches/b%2F2");
  });

  it("AC-c11: names the branch in Kannada on a Kannada page", async () => {
    auth.session = signedIn("kn");
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch(), aBranch({ id: "b-2", nameKn: "ಎರಡು" })],
    });
    await renderPage(aProviderBranch({ nameKn: "ಜಯನಗರ" }));
    expect(screen.getByRole("heading", { level: 1 })).toHaveAttribute("lang", "kn");
    expect(screen.getByRole("option", { name: "ಎರಡು" })).toHaveAttribute("lang", "kn");
    expect(screen.getByRole("button", { name: /ನನ್ನ ಸ್ಥಳ ಬಳಸಿ/ })).toBeVisible();
  });
});

describe("the name", () => {
  it("m1: saves at the latest version, then the next save at the answer's", async () => {
    await renderPage();
    const save = within(section("Name")).getByRole("button", { name: "Save" });
    expect(save).toBeDisabled();
    type("Branch name", " Jayanagar 4th Block ");
    type("Branch name in Kannada (optional)", " ಜಯನಗರ ");
    await act(async () => fireEvent.click(save));
    expect(api.updateBranch).toHaveBeenCalledWith(
      { id: "branch-1", version: 3 },
      { name: "Jayanagar 4th Block", nameKn: "ಜಯನಗರ" },
      PERSON,
    );
    expect(within(section("Name")).getByRole("status")).toHaveTextContent("Saved");
    type("Branch name", "Jayanagar 5th Block");
    await act(async () => fireEvent.click(save));
    expect(api.updateBranch.mock.calls[1]![0]).toEqual({ id: "branch-1", version: 4 });
  });

  it("has nothing to save once typed back to the saved name", async () => {
    await renderPage();
    type("Branch name", "Other");
    type("Branch name", "Jayanagar");
    expect(within(section("Name")).getByRole("button", { name: "Save" })).toBeDisabled();
  });

  it("U51: shows the name's problem, focuses it, and sends nothing", async () => {
    await renderPage();
    type("Branch name", "J");
    await click("Save", section("Name"));
    expect(screen.getByLabelText("Branch name")).toHaveFocus();
    expect(screen.getByText("Use 2 to 120 characters.")).toBeVisible();
    expect(api.updateBranch).not.toHaveBeenCalled();
  });

  it("puts the API's field error under the field", async () => {
    api.updateBranch.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "nameKn", code: "contact_details_not_allowed" }],
    });
    await renderPage();
    type("Branch name in Kannada (optional)", "ಕರೆ 98450 12345");
    await click("Save", section("Name"));
    expect(screen.getByLabelText("Branch name in Kannada (optional)")).toHaveFocus();
  });

  it.each([
    [{ status: "not-found" }, "We can't find this page, or you don't have access to it."],
    [{ status: "refused", code: "other" }, "Something went wrong"],
    [{ status: "invalid", fields: [] }, "Something went wrong"],
    [{ status: "offline" }, "connection"],
  ] as const)("says why a save did nothing (%o)", async (refusal, line) => {
    api.updateBranch.mockResolvedValue(refusal);
    await renderPage();
    type("Branch name", "Jayanagar 4th Block");
    await click("Save", section("Name"));
    expect(within(section("Name")).getByRole("alert").textContent).toMatch(new RegExp(line, "i"));
  });

  it("after a sign-out, keeps what was typed and offers to sign in again", async () => {
    api.updateBranch.mockResolvedValue({ status: "signed-out" });
    await renderPage();
    type("Branch name", "Jayanagar 4th Block");
    await click("Save", section("Name"));
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
    expect(screen.getByLabelText("Branch name")).toHaveValue("Jayanagar 4th Block");
  });

  it("m8: a reload after a 412 flags the edited section and updates the others", async () => {
    api.updateBranch.mockResolvedValue({ status: "conflict" });
    await renderPage();
    type("Branch name", "Mine");
    await click("Save", section("Name"));
    expect(screen.getByText(/This was changed by someone else/)).toBeVisible();
    api.readBranch.mockResolvedValue(
      found(aProviderBranch({ name: "Theirs", version: 9, pincode: "560041" })),
    );
    await click("Reload the latest (your unsaved changes will be lost)");
    expect(api.readBranch).toHaveBeenCalledTimes(2);
    expect(screen.getByLabelText("Branch name")).toHaveValue("Mine");
    expect(within(section("Name")).getByRole("alert")).toHaveTextContent(
      "Someone else changed this branch while you were editing this section.",
    );
    expect(screen.getByLabelText("Pincode")).toHaveValue("560041");
    api.updateBranch.mockImplementation(async (branch) =>
      found(aProviderBranch({ name: "Mine", version: branch.version + 1 })),
    );
    await click("Save", section("Name"));
    expect(api.updateBranch.mock.calls[1]![0]).toEqual({ id: "branch-1", version: 9 });
    expect(within(section("Name")).queryByRole("alert")).toBeNull();
  });

  it("m1: one write at a time; a late answer after the page went is dropped", async () => {
    let answer: (outcome: BranchOutcome<ProviderBranch>) => void = () => {};
    api.updateBranch.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    gps.takeShopFix.mockResolvedValue(fixed(10));
    const view = await renderPage();
    await click("I'm at this branch now – use my location");
    type("Branch name", "Jayanagar 4th Block");
    // Both taps before the page renders again: only the page-wide ref can refuse the second.
    await act(async () => {
      fireEvent.click(within(section("Name")).getByRole("button", { name: "Save" }));
      fireEvent.click(screen.getByRole("button", { name: "Save location" }));
      fireEvent.click(screen.getByRole("button", { name: "Find this address" }));
    });
    expect(api.updateBranch).toHaveBeenCalledOnce();
    expect(api.lookUpAddress).not.toHaveBeenCalled();
    view.unmount();
    await act(async () => answer(found(aProviderBranch({ version: 4 }))));
  });
});
