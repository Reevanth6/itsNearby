import { act, cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type { Publication } from "@/lib/branch-settings-api";
import type { BranchChanges, BranchOutcome, ProviderBranch } from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { click, found, PERSON, section, signedIn, standInForDialogs } from "./branch-test-kit";

// ST-053 slice c2, hiding and archiving (AC-c9; design §33.3, §33.10 item 7; architect m5, m6):
// a sheet with DEC-051's reasons that closes only when the write is done; neither write is
// idempotent, so a 412 reads the branch again and one already done counts as done. Publishing is
// in BranchPage.publish.test.tsx.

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
}));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
}));
const settings = vi.hoisted(() => ({
  publishBranch:
    vi.fn<
      (
        branch: { id: string; version: number },
        key: string,
        guard: CallGuard,
      ) => Promise<BranchOutcome<Publication>>
    >(),
  unpublishBranch:
    vi.fn<
      (
        branch: { id: string; version: number },
        reason: string,
        guard: CallGuard,
      ) => Promise<BranchOutcome<Publication>>
    >(),
  archiveBranch:
    vi.fn<
      (
        branch: { id: string; version: number },
        reason: string,
        guard: CallGuard,
      ) => Promise<BranchOutcome<null>>
    >(),
}));
vi.mock("@/lib/branch-settings-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-settings-api")>()),
  ...settings,
}));
vi.mock("@/lib/branch-preview-api", () => ({ readPreview: () => new Promise(() => {}) }));
let business = aBusiness();
const refresh = vi.fn();
const page = () => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider value={{ business, replace: vi.fn(), reload: vi.fn(), refresh }}>
      <BranchDetailsPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(branch: ProviderBranch) {
  api.readBranch.mockResolvedValue(found(branch));
  return act(async () => render(page()));
}

const summary = (overrides: Partial<BranchSummary> = {}) =>
  aBranch({ status: "DRAFT", publishBlockers: [], hasHours: true, ...overrides });
const publishing = () => section("Before you publish");
const manage = () => section("Hide or archive");
const sheet = () => screen.getByRole("dialog");
const published = (overrides: Partial<ProviderBranch> = {}) =>
  aProviderBranch({ status: "PUBLISHED", version: 4, ...overrides });
let dropDialogs: () => void;

beforeEach(() => {
  auth.session = signedIn();
  business = aBusiness();
  refresh.mockReset();
  dropDialogs = standInForDialogs();
  route.params = { branchId: "branch-1" };
  route.push.mockReset();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [summary()] });
  api.readBranch.mockReset();
  api.updateBranch.mockReset();
  settings.publishBranch.mockReset().mockResolvedValue({
    status: "found",
    value: { branch: published(), warnings: [] },
  });
  settings.unpublishBranch.mockReset().mockResolvedValue({
    status: "found",
    value: { branch: published({ status: "HIDDEN", version: 5 }), warnings: [] },
  });
  settings.archiveBranch.mockReset().mockResolvedValue({ status: "found", value: null });
});

afterEach(() => {
  // A sheet still open closes as the page unmounts, so the stand-ins go after it.
  cleanup();
  dropDialogs();
});

/** A promise answered when the test says. */
const later = <T,>() => {
  let answer: (value: T) => void = () => {};
  const promise = new Promise<T>((resolve) => (answer = resolve));
  return { promise, answer: (value: T) => answer(value) };
};

describe("hiding (AC-c9)", () => {
  it("asks why, sends the reason, and closes only once hidden", async () => {
    await renderPage(published());
    await click("Hide from customers", manage());
    expect(sheet()).toHaveAccessibleName("Hide Jayanagar from customers?");
    const confirm = within(sheet()).getByRole("button", { name: "Hide branch" });
    expect(confirm).toBeDisabled();
    await act(async () =>
      within(sheet()).getByRole("radio", { name: "Updating its details" }).click(),
    );
    await click("Hide branch", sheet());
    expect(settings.unpublishBranch).toHaveBeenCalledWith(
      { id: "branch-1", version: 4 },
      "UPDATING_DETAILS",
      PERSON,
    );
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(within(manage()).getByRole("status")).toHaveTextContent(
      "Hidden. Customers can't find this branch now.",
    );
    expect(within(publishing()).getByText("Now: Hidden from customers")).toBeVisible();
    expect(within(manage()).queryByRole("button", { name: "Hide from customers" })).toBeNull();
    expect(refresh).toHaveBeenCalledOnce(); // BUG-027: its last branch hides the business too
  });

  it("says a refusal inside the sheet, which stays open", async () => {
    settings.unpublishBranch.mockResolvedValue({ status: "offline" });
    await renderPage(published());
    await click("Hide from customers", manage());
    await act(async () => within(sheet()).getByRole("radio", { name: "Another reason" }).click());
    await click("Hide branch", sheet());
    expect(within(sheet()).getByRole("alert")).toBeVisible();
    await click("Keep it as it is", sheet());
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(api.readBranch).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["a 412", { status: "conflict" as const }],
    [
      "a refusal as not published",
      { status: "refused" as const, code: "invalid_state_transition" },
    ],
  ])("m5: after %s, a branch that is already hidden is done", async (_, refusal) => {
    settings.unpublishBranch.mockResolvedValue(refusal);
    await renderPage(published());
    api.readBranch.mockResolvedValue(found(published({ status: "HIDDEN", version: 6 })));
    await click("Hide from customers", manage());
    await act(async () =>
      within(sheet()).getByRole("radio", { name: "Closed for a while" }).click(),
    );
    await click("Hide branch", sheet());
    expect(api.readBranch).toHaveBeenLastCalledWith("branch-1", PERSON);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(within(publishing()).getByText("Now: Hidden from customers")).toBeVisible();
  });

  it("m5: another refusal is said as it came, with no read again", async () => {
    settings.unpublishBranch.mockResolvedValue({ status: "refused", code: "forbidden" });
    await renderPage(published());
    await click("Hide from customers", manage());
    await act(async () => within(sheet()).getByRole("radio", { name: "Another reason" }).click());
    await click("Hide branch", sheet());
    expect(within(sheet()).getByRole("alert")).not.toHaveTextContent(/changed by someone else/);
    expect(api.readBranch).toHaveBeenCalledTimes(1);
  });

  it("m5: after a 412, a branch still published shows the latest and says so", async () => {
    settings.unpublishBranch.mockResolvedValue({ status: "conflict" });
    await renderPage(published());
    api.readBranch.mockResolvedValue(found(published({ name: "Jayanagar East", version: 7 })));
    await click("Hide from customers", manage());
    await act(async () =>
      within(sheet()).getByRole("radio", { name: "Closed for a while" }).click(),
    );
    await click("Hide branch", sheet());
    expect(within(sheet()).getByRole("alert")).toHaveTextContent(/changed by someone else/);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Jayanagar East");
  });

  it("m5: after a 412 whose read fails too, says the 412", async () => {
    settings.unpublishBranch.mockResolvedValue({ status: "conflict" });
    await renderPage(published());
    api.readBranch.mockResolvedValue({ status: "offline" });
    await click("Hide from customers", manage());
    await act(async () =>
      within(sheet()).getByRole("radio", { name: "Closed for a while" }).click(),
    );
    await click("Hide branch", sheet());
    expect(within(sheet()).getByRole("alert")).toHaveTextContent(/changed by someone else/);
  });
});

describe("an answer after the page went (m6)", () => {
  it("is dropped for publish, hide and archive", async () => {
    const publish = later<BranchOutcome<Publication>>();
    settings.publishBranch.mockReturnValue(publish.promise);
    const { unmount } = await renderPage(aProviderBranch());
    await click("Publish branch", publishing());
    unmount();
    await act(async () => publish.answer({ status: "offline" }));

    const hide = later<BranchOutcome<Publication>>();
    settings.unpublishBranch.mockReturnValue(hide.promise);
    const second = await renderPage(published());
    await click("Hide from customers", manage());
    await act(async () => within(sheet()).getByRole("radio", { name: "Another reason" }).click());
    await click("Hide branch", sheet());
    second.unmount();
    await act(async () => hide.answer({ status: "offline" }));

    const archived = later<BranchOutcome<null>>();
    settings.archiveBranch.mockReturnValue(archived.promise);
    const third = await renderPage(aProviderBranch());
    await click("Archive branch", manage());
    await act(async () => within(sheet()).getByRole("radio", { name: "Added twice" }).click());
    await click("Archive for good", sheet());
    third.unmount();
    await act(async () => archived.answer({ status: "found", value: null }));
    expect(route.push).not.toHaveBeenCalled();
  });
});

describe("a 412's reload that lands after a move to another branch", () => {
  // Architect review of main's c2 code: the reload is shown only once the write's answer is
  // taken, so a late one never replaces the next branch's read with the last one's.
  const reloadLater = () => {
    const reload = later<BranchOutcome<ProviderBranch>>();
    api.readBranch.mockReturnValueOnce(reload.promise);
    return reload;
  };
  const moveToBranchTwo = async (view: ReturnType<typeof render>) => {
    api.readBranch.mockResolvedValue(found(aProviderBranch({ id: "branch-2", name: "Two" })));
    route.params = { branchId: "branch-2" };
    await act(async () => view.rerender(page()));
  };
  const changed = () => found(aProviderBranch({ name: "Jayanagar East", version: 8 }));

  it("is dropped after a hide", async () => {
    settings.unpublishBranch.mockResolvedValue({ status: "conflict" });
    const view = await renderPage(published());
    const reload = reloadLater();
    await click("Hide from customers", manage());
    await act(async () => within(sheet()).getByRole("radio", { name: "Another reason" }).click());
    await click("Hide branch", sheet());
    await moveToBranchTwo(view);
    await act(async () => reload.answer(changed()));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Two");
  });

  it("is dropped after an archive", async () => {
    settings.archiveBranch.mockResolvedValue({ status: "conflict" });
    const view = await renderPage(aProviderBranch());
    const reload = reloadLater();
    await click("Archive branch", manage());
    await act(async () => within(sheet()).getByRole("radio", { name: "Added twice" }).click());
    await click("Archive for good", sheet());
    await moveToBranchTwo(view);
    await act(async () => reload.answer(changed()));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Two");
  });
});

describe("archiving (AC-c9)", () => {
  const archive = async (reason: string) => {
    await click("Archive branch", manage());
    expect(sheet()).toHaveAccessibleName("Archive Jayanagar?");
    await act(async () => within(sheet()).getByRole("radio", { name: reason }).click());
    await click("Archive for good", sheet());
  };

  it("sends the reason and goes back to the branches", async () => {
    await renderPage(aProviderBranch());
    await archive("Moved to a new place");
    expect(settings.archiveBranch).toHaveBeenCalledWith(
      { id: "branch-1", version: 3 },
      "MOVED",
      PERSON,
    );
    expect(refresh).toHaveBeenCalledOnce();
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches");
  });

  it("m5: a 404 counts as done", async () => {
    settings.archiveBranch.mockResolvedValue({ status: "not-found" });
    await renderPage(aProviderBranch());
    await archive("Added twice");
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches");
  });

  it("m5: after a 412, a branch that is gone counts as done", async () => {
    settings.archiveBranch.mockResolvedValue({ status: "conflict" });
    await renderPage(aProviderBranch());
    api.readBranch.mockResolvedValue({ status: "not-found" });
    await archive("Closed for good");
    expect(route.push).toHaveBeenCalledWith("/provider/b/business-1/branches");
  });

  it("m5: after a 412, a branch still there shows the latest; the sheet says so", async () => {
    settings.archiveBranch.mockResolvedValue({ status: "conflict" });
    await renderPage(aProviderBranch());
    api.readBranch.mockResolvedValue(
      found(aProviderBranch({ name: "Jayanagar East", version: 8 })),
    );
    await archive("Another reason");
    expect(route.push).not.toHaveBeenCalled();
    expect(within(sheet()).getByRole("alert")).toHaveTextContent(/changed by someone else/);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Jayanagar East");
  });

  it("says a refusal inside the sheet", async () => {
    settings.archiveBranch.mockResolvedValue({ status: "unavailable" });
    await renderPage(aProviderBranch());
    await archive("Another reason");
    expect(route.push).not.toHaveBeenCalled();
    expect(within(sheet()).getByRole("alert")).toBeVisible();
  });
});

// ST-081 slice 3 (design §4.1, §7; J04): read, not changed; the API refuses every write too.
describe("a suspended branch or business", () => {
  it.each([
    ["branch", aBusiness(), "SUSPENDED", true],
    ["business", aBusiness({ operationalStatus: "SUSPENDED" }), "PUBLISHED", false],
  ])(
    "shows a suspended %s's details with every field off, and nothing to publish or hide",
    async (_what, suspended, status, isSaidHere) => {
      business = suspended;
      await renderPage(aProviderBranch({ status }));
      const name = screen.getByLabelText("Branch name");
      expect(name).toBeDisabled();
      for (const control of within(name.closest("fieldset")!).getAllByRole("button")) {
        expect(control).toBeDisabled();
      }
      expect(screen.queryByRole("region", { name: "Before you publish" })).toBeNull();
      expect(screen.queryByRole("button", { name: /Publish|Hide|Archive/ })).toBeNull();
      expect(screen.getByRole("link", { name: /Hours/ })).toBeVisible();
      // The shell says it for the whole business.
      expect(screen.queryByRole("note")?.textContent ?? "").toBe(
        isSaidHere
          ? `${BRAND_NAME} has suspended this branch. Customers can't see it. Contact support.` +
              "Contact support"
          : "",
      );
      business = aBusiness();
    },
  );
});
