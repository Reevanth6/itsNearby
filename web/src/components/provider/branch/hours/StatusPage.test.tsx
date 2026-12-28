import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { BranchSchedule, LiveStatusOptions } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import {
  aSchedule,
  aStatus,
  at,
  CLOSES_AT,
  foundValue,
  HOUR_MS,
  NOW,
  OPTIONS,
} from "./status-test-kit";
import { StatusPage } from "./StatusPage";
import { aBranch, aBusiness } from "../../fixtures";
import { ProviderLocaleProvider } from "../../ProviderLocale";
import { BusinessContext } from "../../useProviderBusiness";
import { PERSON, signedIn } from "../branch-test-kit";

// ST-053 slice d, SCR-WP-08 as shown (design §12, §36.4, §36.8 item 8; AC-d9, AC-d10, AC-d12,
// AC-d13; UX M7, N11, q7; architect D-A7, D-A8): the current line, the lengths with their end
// times, "until closing" and why it can't be chosen, and why a status can't be set at all.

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
  usePathname: () => "/provider/b/business-1/branches/branch-1/status",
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
  readLiveStatusOptions: vi.fn<(guard: CallGuard) => Promise<BranchOutcome<LiveStatusOptions>>>(),
  setLiveStatus: vi.fn(),
  clearLiveStatus: vi.fn(),
}));
vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  ...api,
}));

const route = () =>
  import("@/app/(console)/provider/b/[businessId]/branches/[branchId]/status/page");

const page = (business: ProviderBusiness) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <StatusPage branchId="branch-1" />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(schedule = aSchedule(), business = aBusiness()) {
  api.readSchedule.mockResolvedValue(foundValue(schedule));
  return act(async () => render(page(business)));
}

const radio = (name: string | RegExp) => screen.getByRole("radio", { name });
const button = (name: string) => screen.getByRole("button", { name });
const later = (ms: number) => act(async () => vi.advanceTimersByTime(ms));
let visibility: DocumentVisibilityState = "visible";

beforeEach(() => {
  vi.useFakeTimers({
    toFake: ["Date", "setTimeout", "clearTimeout", "setInterval", "clearInterval"],
  });
  vi.setSystemTime(NOW);
  visibility = "visible";
  Object.defineProperty(document, "visibilityState", {
    configurable: true,
    get: () => visibility,
  });
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readSchedule.mockReset();
  api.readLiveStatusOptions.mockReset().mockResolvedValue(foundValue(OPTIONS));
  api.setLiveStatus.mockReset();
  api.clearLiveStatus.mockReset();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("the live-status page", () => {
  it("AC-d9: names the branch, says none is set, and offers each length with its end", async () => {
    await renderPage();
    expect(api.readSchedule).toHaveBeenCalledWith("branch-1", PERSON);
    expect(api.readLiveStatusOptions).toHaveBeenCalledWith(PERSON);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Live status: Jayanagar");
    expect(document.title).toBe(`Live status – Jayanagar – Meera Tailors – ${BRAND_NAME}`);
    expect(screen.getByRole("link", { name: "Back to Jayanagar" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1",
    );
    expect(screen.getByText("No live status set. Customers see your hours only.")).toBeVisible();
    expect(radio(`1 hour (until about ${at(NOW + HOUR_MS)})`)).not.toBeChecked();
    // The API's default length is chosen until another is.
    expect(radio(`4 hours (until about ${at(NOW + 4 * HOUR_MS)})`)).toBeChecked();
    expect(radio(`12 hours (until about ${at(NOW + 12 * HOUR_MS)})`)).not.toBeChecked();
    // BUG-041: the same time of day, but not today.
    expect(radio(`24 hours (until about ${at(NOW)} tomorrow)`)).not.toBeChecked();
    expect(radio(`Until closing (${at(Date.parse(CLOSES_AT))})`)).toBeEnabled();
    for (const name of ["Available", "Busy", "Unavailable"]) {
      expect(button(name)).toHaveAttribute("aria-pressed", "false");
      expect(button(name)).toBeEnabled();
    }
    // Nothing to clear (D-A7 shows it only for a status left in place).
    expect(screen.queryByRole("button", { name: "Clear live status" })).toBeNull();
  });

  it("is the page the status route draws, for the branch in the URL", async () => {
    api.readSchedule.mockResolvedValue(foundValue(aSchedule()));
    const { default: BranchStatusPage } = await route();
    await act(async () =>
      render(
        <ProviderLocaleProvider>
          <BusinessContext.Provider
            value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
          >
            <BranchStatusPage />
          </BusinessContext.Provider>
        </ProviderLocaleProvider>,
      ),
    );
    expect(api.readSchedule).toHaveBeenCalledWith("branch-1", PERSON);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Live status: Jayanagar");
  });

  it("q7: moves each length's end time on with the clock, and keeps the one chosen", async () => {
    await renderPage();
    const chosen = () => document.querySelector("summary strong");
    expect(chosen()).toHaveTextContent(/^4 hours/);
    fireEvent.click(radio(/^1 hour/));
    expect(radio(/^1 hour/)).toBeChecked();
    expect(chosen()).toHaveTextContent(/^1 hour/);
    await later(60_000);
    expect(radio(`1 hour (until about ${at(NOW + 60_000 + HOUR_MS)})`)).toBeChecked();
  });

  it("marks a Kannada name as Kannada on a Kannada page (NFR-11)", async () => {
    auth.session = signedIn("kn");
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ nameKn: "ಜಯನಗರ" })],
    });
    await renderPage();
    const heading = screen.getByRole("heading", { level: 1 });
    expect(within(heading).getByText("ಜಯನಗರ")).toHaveAttribute("lang", "kn");
  });

  it("M7: shows a current status pressed, with when it ends", async () => {
    const status = aStatus("BUSY", 30 * 60_000, 2);
    await renderPage(aSchedule({ liveStatus: status }));
    expect(
      screen.getByText(`Showing: Busy, until ${at(Date.parse(status.expiresAt))}`),
    ).toBeVisible();
    expect(button("Busy")).toHaveAttribute("aria-pressed", "true");
    expect(button("Available")).toHaveAttribute("aria-pressed", "false");
    expect(button("Clear live status")).toBeEnabled();
  });

  it("M7: says a status the server no longer counts is not recently confirmed", async () => {
    await renderPage(aSchedule({ liveStatus: aStatus("BUSY", 30 * 60_000, 2, false) }));
    expect(screen.getByText("Not recently confirmed (last: Busy)")).toHaveClass("trust-stale");
    expect(button("Busy")).toHaveAttribute("aria-pressed", "false");
  });

  it("M7: counts the hours since a run-out status was set by this clock", async () => {
    // Still current to the server's read, but its end has passed here.
    await renderPage(aSchedule({ liveStatus: aStatus("AVAILABLE", 3 * HOUR_MS, 2) }));
    expect(screen.getByText("Not recently confirmed (last: Available, set 3 h ago)")).toBeVisible();
    expect(button("Available")).toHaveAttribute("aria-pressed", "false");
  });

  it("M7: turns the line to not recently confirmed the moment the status runs out", async () => {
    // It runs out between two of the clock's minute ticks, so only its own timer turns it.
    const status = aStatus("AVAILABLE", 50.5 * 60_000, 1);
    await renderPage(aSchedule({ liveStatus: status }));
    await later(9.5 * 60_000 - 1);
    expect(button("Available")).toHaveAttribute("aria-pressed", "true");
    await later(1);
    expect(screen.getByText("Not recently confirmed (last: Available, set 1 h ago)")).toBeVisible();
    expect(button("Available")).toHaveAttribute("aria-pressed", "false");
  });

  it("names a status it doesn't know as another status", async () => {
    await renderPage(aSchedule({ liveStatus: aStatus("ON_LEAVE", 0, 1) }));
    expect(screen.getByText(/^Showing: Another status, until/)).toBeVisible();
  });

  it.each([
    [false, "You're closed now, so “until closing” isn't available."],
    [null, "Set your opening hours to use “until closing”."],
  ])("AC-d10: says why until closing can't be chosen (open now: %s)", async (isOpen, why) => {
    await renderPage(aSchedule({ isOpenNow: isOpen, untilClosingEndsAt: null }));
    const closing = radio("Until closing");
    expect(closing).toBeDisabled();
    expect(closing).toHaveAccessibleDescription(why);
  });

  it("AC-d10: falls back to the default length when until closing goes away", async () => {
    await renderPage();
    fireEvent.click(radio(/^Until closing/));
    expect(radio(/^Until closing/)).toBeChecked();
    api.readSchedule.mockResolvedValue(
      foundValue(aSchedule({ isOpenNow: false, untilClosingEndsAt: null })),
    );
    await act(async () => fireEvent.focus(window));
    // The fold's line says the length that a tap now sets.
    expect(screen.getByText(/^4 hours/, { selector: "summary strong" })).toBeInTheDocument();
    expect(radio("Until closing")).not.toBeChecked();
    expect(radio(/^4 hours/)).toBeChecked();
  });

  it("chooses nothing, and sends nothing, while the lengths are still read", async () => {
    api.readLiveStatusOptions.mockReturnValue(new Promise(() => {}));
    await renderPage();
    expect(screen.queryByRole("radio", { name: /hour/ })).toBeNull();
    expect(button("Available")).toBeDisabled();
  });

  it("says the lengths couldn't be read, and reads them again", async () => {
    api.readLiveStatusOptions.mockResolvedValueOnce({ status: "unavailable" });
    await renderPage();
    expect(screen.getByText("We couldn't load this. Try again.")).toBeVisible();
    expect(screen.queryByRole("group", { name: "For how long" })).toBeNull();
    expect(button("Available")).toBeDisabled();
    await act(async () => fireEvent.click(button("Try again")));
    expect(api.readLiveStatusOptions).toHaveBeenCalledTimes(2);
    expect(radio(/^4 hours/)).toBeChecked();
    expect(button("Available")).toBeEnabled();
  });
});

describe("a status that can't be set", () => {
  it.each([
    [
      "AC-d12: a business not managed by its owner",
      aBusiness({ managementStatus: "UNMANAGED" }),
      aBranch(),
      "Live status can be set once your business is managed by you.",
    ],
    [
      "AC-d12: a closed business",
      aBusiness({ operationalStatus: "TEMPORARILY_CLOSED" }),
      aBranch(),
      "Live status can't be set while your business is closed.",
    ],
    [
      "N11: a branch customers can't see",
      aBusiness(),
      aBranch({ status: "DRAFT" }),
      "Publish this branch to set its live status.",
    ],
  ])("%s says why, with no way to set one", async (_, business, summary, why) => {
    list.readBusinessBranches.mockResolvedValue({ status: "found", value: [summary] });
    await renderPage(aSchedule(), business);
    expect(screen.getByRole("note")).toHaveTextContent(why);
    expect(screen.queryByRole("radio")).toBeNull();
    expect(screen.queryByRole("button", { name: "Available" })).toBeNull();
  });

  it("D-A7: still lets a status left from before be cleared", async () => {
    const business = aBusiness({ operationalStatus: "TEMPORARILY_CLOSED" });
    await renderPage(aSchedule({ liveStatus: aStatus("AVAILABLE", 0, 2) }), business);
    expect(button("Clear live status")).toBeEnabled();
  });

  it("AC-d13: says so while the device is offline, and offers it again once online", async () => {
    await renderPage();
    act(() => void window.dispatchEvent(new Event("offline")));
    expect(screen.getByRole("note")).toHaveTextContent(
      "You're offline – the live status can't be set now.",
    );
    expect(screen.queryByRole("button", { name: "Busy" })).toBeNull();
    act(() => void window.dispatchEvent(new Event("online")));
    expect(screen.queryByRole("note")).toBeNull();
    expect(button("Busy")).toBeEnabled();
  });
});

describe("the page coming back into view", () => {
  it("D-A8: reads the status again on focus, as another device may have set it", async () => {
    await renderPage();
    api.readSchedule.mockResolvedValue(
      foundValue(aSchedule({ liveStatus: aStatus("BUSY", 0, 1), liveStatusTag: "tag-2" })),
    );
    await act(async () => fireEvent.focus(window));
    expect(api.readSchedule).toHaveBeenCalledTimes(2);
    expect(button("Busy")).toHaveAttribute("aria-pressed", "true");
  });

  it("reads again when the tab is shown, not when it is hidden", async () => {
    await renderPage();
    visibility = "hidden";
    await act(async () => void document.dispatchEvent(new Event("visibilitychange")));
    expect(api.readSchedule).toHaveBeenCalledTimes(1);
    visibility = "visible";
    await act(async () => void document.dispatchEvent(new Event("visibilitychange")));
    expect(api.readSchedule).toHaveBeenCalledTimes(2);
  });
});

// ST-081 slice 3 (design §4.1, J04): a status can be taken down, and none set.
it.each([
  ["business", aBusiness({ operationalStatus: "SUSPENDED" }), "PUBLISHED"],
  ["branch", aBusiness(), "SUSPENDED"],
])("lets a suspended %s's status be cleared, and none be set", async (_what, business, status) => {
  list.readBusinessBranches.mockResolvedValue({ status: "found", value: [aBranch({ status })] });
  await renderPage(aSchedule({ liveStatus: aStatus("BUSY", 0, 2) }), business);
  expect(screen.getByText("Live status can't be set while it is suspended.")).toBeVisible();
  expect(button("Clear live status")).toBeEnabled();
});
