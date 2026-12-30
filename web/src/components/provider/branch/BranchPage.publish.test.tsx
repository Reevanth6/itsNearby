import { act, cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type { Publication } from "@/lib/branch-settings-api";
import type { BranchChanges, BranchOutcome, ProviderBranch } from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import {
  click,
  found,
  PERSON,
  section,
  serviceArea,
  signedIn,
  standInForDialogs,
} from "./branch-test-kit";

// ST-053 slice c2, publishing (AC-c8; design §33.3, §33.10 item 7; architect m2, m4; security
// S-57): the checklist from API-40.6b with a link to each fix, and publish with one key per
// version. Hiding and archiving are in BranchPage.manage.test.tsx.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ push: vi.fn() }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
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
const published = (overrides: Partial<ProviderBranch> = {}) =>
  aProviderBranch({ status: "PUBLISHED", version: 4, ...overrides });

beforeEach(() => {
  auth.session = signedIn();
  business = aBusiness();
  refresh.mockReset();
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

describe("the checklist", () => {
  it("AC-c8, m2: lists 40.6b's checks, each linked to what fixes it", async () => {
    const publishBlockers = [
      "business_not_verified",
      "business_not_publishable",
      "branch_not_publishable",
      "public_phone_missing",
      "public_location_missing",
      "service_area_missing",
      "location_under_review",
      "a_new_check",
    ];
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [summary({ id: "branch-2" }), summary({ publishBlockers })],
    });
    await renderPage(aProviderBranch());
    const items = within(publishing()).getAllByRole("listitem");
    expect(
      items.map((item) => [item.textContent, item.querySelector("a")?.getAttribute("href")]),
    ).toEqual([
      ["Your business needs to be verified.", "/provider/b/business-1"],
      ["Your business is hidden or suspended.", "/provider/b/business-1/profile"],
      ["Our team has suspended this branch. Contact support to ask why.", undefined],
      ["Add a phone number customers can call.", "#branch-contacts"],
      ["Set this branch's location.", "#branch-location"],
      ["Set the areas you serve.", "#branch-area"],
      ["Your location is waiting for a check by our team.", "#branch-location"],
      ["Something else needs fixing. Reload the page to see what.", undefined],
    ]);
    expect(within(publishing()).getByText("Now: Draft – not published")).toBeVisible();
  });

  it("m2: says it is ready, and that hours are only a warning", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [summary({ hasHours: false })],
    });
    await renderPage(aProviderBranch());
    expect(within(publishing()).getByText("Everything customers need is here.")).toBeVisible();
    expect(within(publishing()).getByRole("note")).toHaveTextContent(
      "Add opening hours so customers know when to come. You can publish without them.",
    );
    expect(within(publishing()).getByRole("button", { name: "Publish branch" })).toBeEnabled();
  });

  it("shows no checklist without the list, and a status it doesn't know as sent", async () => {
    list.readBusinessBranches.mockResolvedValue({ status: "unavailable" });
    await renderPage(aProviderBranch({ status: "SOMETHING_NEW" }));
    expect(within(publishing()).getByText("Now: SOMETHING_NEW")).toBeVisible();
    expect(within(publishing()).queryByText("Everything customers need is here.")).toBeNull();
    expect(within(publishing()).queryByRole("button", { name: "Publish branch" })).toBeNull();
  });

  it("S-57, m4: a manager sees the checklist but no publish, hide or archive", async () => {
    business = aBusiness({ roles: ["BRANCH_MANAGER"], permissions: ["branch.profile.edit"] });
    await renderPage(published());
    expect(
      within(publishing()).getByText(
        "Only the business's owner can publish, hide or archive this branch.",
      ),
    ).toBeVisible();
    expect(screen.queryByRole("button", { name: /Publish|Hide|Archive/ })).toBeNull();
    expect(screen.queryByRole("region", { name: "Hide or archive" })).toBeNull();
  });
});

describe("publishing", () => {
  it("AC-c8: publishes at the page's version and shows the branch the API answered", async () => {
    settings.publishBranch.mockResolvedValue({
      status: "found",
      value: { branch: published(), warnings: ["hours_missing"] },
    });
    await renderPage(aProviderBranch({ version: 3 }));
    await click("Publish branch", publishing());
    expect(settings.publishBranch).toHaveBeenCalledWith(
      { id: "branch-1", version: 3 },
      expect.any(String),
      PERSON,
    );
    expect(within(publishing()).getByRole("status")).toHaveTextContent(
      "Published. Customers can find this branch now.",
    );
    expect(within(publishing()).getByText("Now: Published")).toBeVisible();
    expect(within(publishing()).getByRole("note")).toHaveTextContent(/Add opening hours/);
    expect(within(manage()).getByRole("button", { name: "Hide from customers" })).toBeVisible();
    // BUG-027: a first branch publishes the business too, which the next page goes by.
    expect(refresh).toHaveBeenCalledOnce();
    // m2: the checklist is read again for the new version.
    expect(list.readBusinessBranches).toHaveBeenCalledTimes(2);
  });

  it("m2: keeps the checklist shown while 40.6b is read again", async () => {
    list.readBusinessBranches
      .mockResolvedValueOnce({ status: "found", value: [summary({ hasHours: false })] })
      .mockReturnValueOnce(new Promise(() => {}));
    await renderPage(aProviderBranch());
    await click("Publish branch", publishing());
    expect(list.readBusinessBranches).toHaveBeenCalledTimes(2);
    expect(within(publishing()).getByText("Everything customers need is here.")).toBeVisible();
  });

  it("AC-c8: a refused publish lists every check, and the branch stays a draft", async () => {
    settings.publishBranch.mockResolvedValue({
      status: "invalid",
      fields: [
        { field: "contacts", code: "public_phone_missing" },
        { field: "serviceAreas", code: "service_area_missing" },
      ],
    });
    await renderPage(aProviderBranch());
    await click("Publish branch", publishing());
    const alert = within(publishing()).getByRole("alert");
    expect(alert).toHaveTextContent(/^This branch can't be published yet:/);
    expect(within(alert).getByRole("link", { name: "Set the areas you serve." })).toHaveAttribute(
      "href",
      "#branch-area",
    );
    expect(within(publishing()).getByText("Now: Draft – not published")).toBeVisible();
  });

  it("API-40.13: a retry at one version sends the same key; a new version, a new one", async () => {
    settings.publishBranch.mockResolvedValueOnce({ status: "offline" });
    settings.publishBranch.mockResolvedValueOnce({ status: "conflict" });
    await renderPage(aProviderBranch({ status: "HIDDEN", version: 3 }));
    await click("Publish branch", publishing());
    expect(within(publishing()).getByRole("alert")).toBeVisible();
    await click("Publish branch", publishing());
    const [first, second] = settings.publishBranch.mock.calls.map((call) => call[1]);
    expect(second).toBe(first);
    expect(within(publishing()).getByRole("alert")).toHaveTextContent(/changed by someone else/);
    api.readBranch.mockResolvedValue(found(aProviderBranch({ status: "HIDDEN", version: 4 })));
    await click("Reload the latest (your unsaved changes will be lost)", publishing());
    await click("Publish branch", publishing());
    expect(settings.publishBranch.mock.calls[2]![0]).toEqual({ id: "branch-1", version: 4 });
    expect(settings.publishBranch.mock.calls[2]![1]).not.toBe(first);
  });

  it("S-65: a replayed publish, which holds no private address, keeps the page's", async () => {
    const replayed = serviceArea();
    const answered = { status: "PUBLISHED" as const, version: replayed.version + 1 };
    settings.publishBranch.mockResolvedValue({
      status: "found",
      value: { branch: { ...replayed, ...answered, privateAddress: null }, warnings: [] },
    });
    await renderPage(serviceArea());
    await click("Publish branch", publishing());
    expect(within(publishing()).getByText("Now: Published")).toBeVisible();
    expect(screen.getByLabelText("House or flat number, building and street")).toHaveValue(
      "2nd Cross",
    );
  });
});

describe("View public listing (02 §8, DEC-102)", () => {
  const publicPage = () => screen.queryByRole("link", { name: "View public listing" });

  it("opens a published branch's public page, in a tab of its own", async () => {
    await renderPage(published());
    expect(publicPage()).toHaveAttribute("href", "/en/b/branch-1");
    expect(publicPage()).toHaveAttribute("target", "_blank");
    expect(publicPage()).toHaveAttribute("rel", "noopener noreferrer");
  });

  it.each([
    ["a draft", "DRAFT", aBusiness()],
    ["a hidden branch", "HIDDEN", aBusiness()],
    ["a suspended branch", "SUSPENDED", aBusiness()],
    [
      "a branch of a suspended business",
      "PUBLISHED",
      aBusiness({ operationalStatus: "SUSPENDED" }),
    ],
  ])("isn't offered for %s, as there is no such page", async (_what, status, owner) => {
    business = owner;
    await renderPage(aProviderBranch({ status }));
    expect(screen.getByRole("link", { name: "Live status" })).toBeVisible();
    expect(publicPage()).toBeNull();
  });
});

describe("published, hidden and published again", () => {
  let dropDialogs = () => {};

  afterEach(() => {
    // The unmount closes a sheet, so the stand-ins go after it.
    cleanup();
    dropDialogs();
  });

  it("BUG-058: only the last result is said", async () => {
    dropDialogs = standInForDialogs();
    const said = (part: HTMLElement) => within(part).getByRole("status");
    await renderPage(published({ status: "DRAFT", version: 3 }));
    await click("Publish branch", publishing());
    expect(said(publishing())).toHaveTextContent("Published. Customers can find this branch now.");

    await click("Hide from customers", manage());
    await act(async () =>
      within(screen.getByRole("dialog")).getByRole("radio", { name: "Another reason" }).click(),
    );
    await click("Hide branch", screen.getByRole("dialog"));
    expect(said(manage())).toHaveTextContent("Hidden. Customers can't find this branch now.");
    expect(said(publishing())).toBeEmptyDOMElement();

    await click("Publish branch", publishing());
    expect(said(publishing())).toHaveTextContent("Published. Customers can find this branch now.");
    expect(said(manage())).toBeEmptyDOMElement();
  });
});
