import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { BranchSchedule, HoursAnswer, RegularHours } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aSchedule, hours } from "./hours-fixtures";
import { HoursPage } from "./HoursPage";
import { BusinessWordsContext, GENERAL_WORDS } from "../../business-words";
import { aBranch, aBusiness } from "../../fixtures";
import { ProviderLocaleProvider } from "../../ProviderLocale";
import { BusinessContext } from "../../useProviderBusiness";
import { click, PERSON, signedIn } from "../branch-test-kit";

// ST-053 slice d, SCR-WP-07's gate and frame (design §36.8 items 1–3; S-57, S-69; architect m6):
// the schedule and 40.6b's list, a branch of another business not found, a section per kind.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1/hours",
  useRouter: () => ({ push: vi.fn() }),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({
  readSchedule: vi.fn<(id: string, guard: CallGuard) => Promise<BranchOutcome<BranchSchedule>>>(),
  setHours:
    vi.fn<
      (
        branch: { id: string; version: number },
        regular: RegularHours[],
        guard: CallGuard,
      ) => Promise<BranchOutcome<HoursAnswer>>
    >(),
  removeSpecialHours:
    vi.fn<(id: string, rowId: string, guard: CallGuard) => Promise<BranchOutcome<null>>>(),
}));
vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  ...api,
}));

const frame = (children: React.ReactNode, words = GENERAL_WORDS) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BusinessWordsContext.Provider value={words}>{children}</BusinessWordsContext.Provider>
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

const found = (schedule: BranchSchedule): BranchOutcome<BranchSchedule> => ({
  status: "found",
  value: schedule,
});

async function renderPage(schedule = aSchedule()) {
  api.readSchedule.mockResolvedValue(found(schedule));
  return act(async () => render(frame(<BranchHoursPage />)));
}

// The route, as the app renders it: the branch id comes from the URL.
const route = () =>
  import("@/app/(console)/provider/b/[businessId]/branches/[branchId]/hours/page");
let BranchHoursPage: Awaited<ReturnType<typeof route>>["default"];
beforeAll(async () => {
  BranchHoursPage = (await route()).default;
});
const region = (name: string) => screen.getByRole("region", { name });

beforeEach(() => {
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readSchedule.mockReset();
  api.setHours.mockReset();
  api.removeSpecialHours.mockReset();
});

afterEach(cleanup);

describe("the hours page's gate", () => {
  it("waits for the schedule and the branch list", async () => {
    api.readSchedule.mockReturnValue(new Promise(() => {}));
    await act(async () => render(frame(<BranchHoursPage />)));
    expect(document.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(api.readSchedule).toHaveBeenCalledWith("branch-1", PERSON);
  });

  it("says a schedule it couldn't read, and reads both again on Try again", async () => {
    api.readSchedule.mockResolvedValue({ status: "unavailable" });
    await act(async () => render(frame(<BranchHoursPage />)));
    expect(screen.getByText("We couldn't load this. Try again.")).toBeVisible();
    api.readSchedule.mockResolvedValue(found(aSchedule()));
    await click("Try again");
    expect(api.readSchedule).toHaveBeenCalledTimes(2);
    expect(list.readBusinessBranches).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("heading", { level: 1 })).toBeVisible();
  });

  it("says a branch it can't find", async () => {
    api.readSchedule.mockResolvedValue({ status: "not-found" });
    await act(async () => render(frame(<BranchHoursPage />)));
    expect(
      screen.getByText("We can't find this page, or you don't have access to it."),
    ).toBeVisible();
  });

  it("says a branch list it couldn't read", async () => {
    list.readBusinessBranches.mockResolvedValue({ status: "unavailable" });
    await renderPage();
    expect(screen.getByText("We couldn't load this. Try again.")).toBeVisible();
    expect(screen.queryByRole("heading", { level: 1 })).toBeNull();
  });

  it("S-57: finds no branch the route's business doesn't list", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ id: "branch-2" })],
    });
    await renderPage();
    expect(
      screen.getByText("We can't find this page, or you don't have access to it."),
    ).toBeVisible();
    expect(screen.queryByRole("region", { name: "Opening hours" })).toBeNull();
  });
});

describe("the hours page", () => {
  it("names the branch, links back to it, and shows the opening hours only", async () => {
    await renderPage();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Hours and holidays: Jayanagar",
    );
    expect(document.title).toMatch(/^Hours – Jayanagar – Meera Tailors/);
    expect(screen.getByRole("link", { name: "Back to Jayanagar" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1",
    );
    expect(screen.getByRole("link", { name: "Products and services" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog",
    );
    expect(region("Opening hours")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Service hours" })).toBeNull();
    expect(region("Holidays and special hours")).toBeVisible();
  });

  it("names the list as its business does (BUG-054)", async () => {
    api.readSchedule.mockResolvedValue(found(aSchedule()));
    const words = { kind: "service", isStay: false } as const;
    await act(async () => render(frame(<BranchHoursPage />, words)));
    expect(screen.getByRole("link", { name: "Services" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog",
    );
  });

  it("offers at most 50 other branches, and says how many there are (S-70)", async () => {
    const many = Array.from({ length: 52 }, (_, index) =>
      aBranch({ id: index === 0 ? "branch-1" : `other-${index}`, name: `Branch ${index}` }),
    );
    list.readBusinessBranches.mockResolvedValue({ status: "found", value: [...many, many[3]!] });
    await renderPage();
    fireEvent.click(screen.getByRole("checkbox", { name: "Your other branches" }));
    expect(screen.getByText("Showing the first 50 of your 51 other branches.")).toBeVisible();
  });

  it("marks a Kannada name as Kannada on a Kannada page", async () => {
    auth.session = signedIn("kn");
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ nameKn: "ಜಯನಗರ" })],
    });
    await renderPage();
    const heading = screen.getByRole("heading", { level: 1 });
    expect(within(heading).getByText("ಜಯನಗರ")).toHaveAttribute("lang", "kn");
  });

  it("shows a kind the branch has, and adds another in the kinds' order", async () => {
    await renderPage(
      aSchedule({
        regularHours: [hours(1, "09:00", "18:00"), hours(1, "20:00", "22:00", "EMERGENCY")],
      }),
    );
    expect(region("Emergency hours")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Add emergency hours" })).toBeNull();
    await click("Add service hours");
    expect(screen.queryByRole("button", { name: "Add service hours" })).toBeNull();
    const titles = screen.getAllByRole("heading", { level: 2 }).map((head) => head.textContent);
    expect(titles).toEqual([
      "Opening hours",
      "Service hours",
      "Emergency hours",
      "Holidays and special hours",
    ]);
  });

  it("m6: starts again for another branch, keeping nothing typed for the last", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch(), aBranch({ id: "branch-2", name: "Indiranagar" })],
    });
    api.readSchedule.mockImplementation(async (id) =>
      found(aSchedule({ branchId: id, name: id === "branch-1" ? "Jayanagar" : "Indiranagar" })),
    );
    const view = await act(async () => render(frame(<HoursPage branchId="branch-1" />)));
    const monday = within(region("Opening hours")).getByRole("group", { name: "Monday" });
    await act(async () => within(monday).getByLabelText("Closed").click());
    expect(within(monday).getByLabelText("Closed")).toBeChecked();
    await act(async () => view.rerender(frame(<HoursPage branchId="branch-2" />)));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Indiranagar");
    const again = within(region("Opening hours")).getByRole("group", { name: "Monday" });
    expect(within(again).getByLabelText("Set times")).toBeChecked();
  });

  it("reads the schedule again after a holiday's change, for the version it moved", async () => {
    const holiday = {
      id: "special-1",
      dateFrom: "2099-01-26",
      dateTo: "2099-01-26",
      kind: "CLOSED",
      opensAt: null,
      closesAt: null,
      note: null,
    };
    await renderPage(aSchedule({ specialHours: [holiday] }));
    api.removeSpecialHours.mockResolvedValue({ status: "found", value: null });
    api.readSchedule.mockResolvedValue(found(aSchedule({ version: 4 })));
    await click("Delete 26 Jan");
    expect(api.readSchedule).toHaveBeenCalledTimes(2);
    expect(screen.getByText("No holidays or special hours coming up.")).toBeVisible();
    // The weekly save now names the version the holiday's change moved to.
    api.setHours.mockResolvedValue({
      status: "found",
      value: { version: 5, regularHours: [], specialHours: [] },
    });
    const monday = within(region("Opening hours")).getByRole("group", { name: "Monday" });
    await act(async () => within(monday).getByLabelText("Closed").click());
    await click("Save Opening hours");
    expect(api.setHours).toHaveBeenCalledWith(
      { id: "branch-1", version: 4 },
      [hours(2, "00:00", "24:00")],
      PERSON,
    );
  });

  it("keeps the page as it was when that read fails", async () => {
    const holiday = {
      id: "special-1",
      dateFrom: "2099-01-26",
      dateTo: "2099-01-26",
      kind: "CLOSED",
      opensAt: null,
      closesAt: null,
      note: null,
    };
    await renderPage(aSchedule({ specialHours: [holiday] }));
    api.removeSpecialHours.mockResolvedValue({ status: "found", value: null });
    api.readSchedule.mockResolvedValue({ status: "unavailable" });
    await click("Delete 26 Jan");
    expect(api.readSchedule).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("button", { name: "Delete 26 Jan" })).toBeVisible();
  });
});

// ST-081 slice 3 (J04): the hours show, and none can be changed.
it("shows a suspended branch's hours with every control off, and says why", async () => {
  list.readBusinessBranches.mockResolvedValue({
    status: "found",
    value: [aBranch({ status: "SUSPENDED" })],
  });
  await renderPage();
  expect(screen.getByRole("note")).toHaveTextContent(`${BRAND_NAME} has suspended this branch.`);
  const controls = screen.getAllByRole("button");
  expect(controls.length).toBeGreaterThan(0);
  for (const control of controls) expect(control).toBeDisabled();
});
