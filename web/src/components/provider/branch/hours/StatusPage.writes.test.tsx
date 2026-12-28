import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { BranchSchedule, LiveStatusOptions } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aSchedule, aStatus, at, foundValue, HOUR_MS, NOW, OPTIONS } from "./status-test-kit";
import { StatusPage } from "./StatusPage";
import { aBranch, aBusiness } from "../../fixtures";
import { ProviderLocaleProvider } from "../../ProviderLocale";
import { BusinessContext } from "../../useProviderBusiness";
import { PERSON, signedIn } from "../branch-test-kit";

// ST-053 slice d, SCR-WP-08's writes (design §36.4, §36.8 item 8; AC-d10, AC-d11; architect
// D-A3, D-A8): a set at the tag read with its key kept until an answer, a 412 or 422 read again,
// and a clear that reads the tag it moved.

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

const iso = (ms: number) => new Date(ms).toISOString();
/** API-40.12's answer to a set at `setAt` on the server's clock, for `hours`. */
const setAnswer = (status: string, setAt: number, hours: number, tag = "tag-2") => ({
  status: "found",
  value: { status, setAt: iso(setAt), expiresAt: iso(setAt + hours * HOUR_MS), tag },
});
const keyOf = (call: number) => api.setLiveStatus.mock.calls[call]![2] as string;
const press = (name: string) => act(async () => fireEvent.click(button(name)));
const alert = () => screen.getByRole("alert");

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((settle) => (resolve = settle));
  return { promise, resolve };
}

describe("setting the status", () => {
  it("says that a status of a whole day ends tomorrow (BUG-041)", async () => {
    api.setLiveStatus.mockResolvedValue(setAnswer("BUSY", NOW, 24));
    await renderPage();
    fireEvent.click(radio(/^24 hours/));
    await press("Busy");

    const ends = `${at(NOW)} tomorrow`;
    expect(screen.getByText(`Showing: Busy, until ${ends}`)).toBeVisible();
    expect(screen.getByText(`Customers now see “Busy” until ${ends}.`)).toBeVisible();
  });

  it("AC-d11: sends the status and length at the tag read, then shows it as set", async () => {
    api.setLiveStatus.mockResolvedValue(setAnswer("AVAILABLE", NOW, 4));
    await renderPage();
    await press("Available");
    expect(api.setLiveStatus).toHaveBeenCalledWith(
      { branchId: "branch-1", liveStatusTag: "tag-1" },
      { status: "AVAILABLE", durationHours: 4 },
      expect.any(String),
      PERSON,
    );
    const ends = at(NOW + 4 * HOUR_MS);
    expect(screen.getByText(`Showing: Available, until ${ends}`)).toBeVisible();
    expect(button("Available")).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("status")).toHaveTextContent(
      `Customers now see “Available” until ${ends}.`,
    );
    // The next change names the answer's tag, without a read in between.
    api.setLiveStatus.mockResolvedValue(setAnswer("BUSY", NOW, 2, "tag-3"));
    await press("Busy");
    expect(api.setLiveStatus.mock.calls[1]![0]).toEqual({
      branchId: "branch-1",
      liveStatusTag: "tag-2",
    });
    expect(api.readSchedule).toHaveBeenCalledTimes(1);
  });

  it("AC-d10: sends until closing as the API names it", async () => {
    api.setLiveStatus.mockResolvedValue(setAnswer("BUSY", NOW, 10));
    await renderPage();
    fireEvent.click(radio(/^Until closing/));
    await press("Busy");
    expect(api.setLiveStatus.mock.calls[0]![1]).toEqual({ status: "BUSY", until: "CLOSING" });
  });

  it("D-A8: times the status from the answer's arrival, as this clock may be off", async () => {
    // The device's clock is two hours ahead of the server's: by its own `expiresAt`, the status
    // would have run out an hour before it was set.
    api.setLiveStatus.mockResolvedValue(setAnswer("AVAILABLE", NOW - 2 * HOUR_MS, 1));
    await renderPage();
    await press("Available");
    expect(button("Available")).toHaveAttribute("aria-pressed", "true");
    await later(HOUR_MS - 1);
    expect(button("Available")).toHaveAttribute("aria-pressed", "true");
    await later(1);
    expect(button("Available")).toHaveAttribute("aria-pressed", "false");
    expect(
      screen.getByText(/^Not recently confirmed \(last: Available, set 3 h ago\)/),
    ).toBeVisible();
  });

  it.each([
    [
      { status: "offline" },
      `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`,
    ],
    [
      { status: "unavailable" },
      `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`,
    ],
    [
      { status: "rate-limited", retryAfterSeconds: 3600 },
      "Too many changes. Try again within 1 hour.",
    ],
    [{ status: "rate-limited", retryAfterSeconds: null }, "Too many changes. Try again later."],
    [
      { status: "refused", code: "idempotency_in_progress" },
      "Your last change is still being saved. Try again in a moment.",
    ],
  ])("keeps the key for the same change after an answer not given (%o)", async (outcome, line) => {
    api.setLiveStatus.mockResolvedValue(setAnswer("BUSY", NOW, 2)).mockResolvedValueOnce(outcome);
    await renderPage();
    await press("Busy");
    expect(alert()).toHaveTextContent(line);
    expect(button("Busy")).toHaveAttribute("aria-pressed", "false");
    await press("Busy");
    // A retry is the same change, so the API replays it rather than setting it twice.
    expect(keyOf(1)).toBe(keyOf(0));
    expect(screen.queryByRole("alert")).toBeNull();
    // Once answered, the same change again is a new one.
    await press("Busy");
    expect(keyOf(2)).not.toBe(keyOf(1));
  });

  it("drops the key after a definite refusal, and says it went wrong", async () => {
    api.setLiveStatus.mockResolvedValue({ status: "refused", code: "idempotency_key_reused" });
    await renderPage();
    await press("Busy");
    expect(alert()).toHaveTextContent("Something went wrong. Try again.");
    await press("Busy");
    expect(keyOf(1)).not.toBe(keyOf(0));
  });

  it.each([
    [{ status: "conflict" }, "The status was changed elsewhere. This is the latest."],
    [
      { status: "refused", code: "invalid_state_transition" },
      "This status can't be set now. This page shows what's true now.",
    ],
  ])(
    "AC-d11: reads the schedule again after %o, and shows what is true now",
    async (outcome, line) => {
      api.setLiveStatus.mockResolvedValue(outcome);
      await renderPage();
      api.readSchedule.mockResolvedValue(
        foundValue(aSchedule({ liveStatus: aStatus("UNAVAILABLE", 0, 4), liveStatusTag: "tag-9" })),
      );
      await press("Busy");
      expect(api.readSchedule).toHaveBeenCalledTimes(2);
      expect(alert()).toHaveTextContent(line);
      expect(button("Unavailable")).toHaveAttribute("aria-pressed", "true");
    },
  );

  it("keeps the page as it was when the read after a 412 fails", async () => {
    api.setLiveStatus.mockResolvedValue({ status: "conflict" });
    await renderPage();
    api.readSchedule.mockResolvedValue({ status: "unavailable" });
    await press("Busy");
    expect(alert()).toHaveTextContent("The status was changed elsewhere. This is the latest.");
    expect(screen.getByText("No live status set. Customers see your hours only.")).toBeVisible();
  });

  it("sends one change at a time, and reads nothing back while it is on its way", async () => {
    const sent = deferred<unknown>();
    api.setLiveStatus.mockReturnValue(sent.promise);
    await renderPage();
    await press("Busy");
    for (const name of ["Available", "Busy", "Unavailable"]) {
      expect(button(name)).toBeDisabled();
      expect(button(name)).toHaveAttribute("aria-busy", "true");
    }
    expect(radio(/^4 hours/)).toBeDisabled();
    // A read now could land after the set's answer and put the old status back.
    await act(async () => fireEvent.focus(window));
    expect(api.readSchedule).toHaveBeenCalledTimes(1);
    await act(async () => sent.resolve(setAnswer("BUSY", NOW, 2)));
    expect(button("Busy")).toHaveAttribute("aria-pressed", "true");
    expect(button("Busy")).toHaveAttribute("aria-busy", "false");
  });

  it("does nothing with an answer that comes after the page went", async () => {
    const sent = deferred<unknown>();
    api.setLiveStatus.mockReturnValue(sent.promise);
    const { unmount } = await renderPage();
    await press("Busy");
    unmount();
    await act(async () => sent.resolve(setAnswer("BUSY", NOW, 2)));
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("says nothing of a set that a later read no longer shows", async () => {
    api.setLiveStatus.mockResolvedValue(setAnswer("BUSY", NOW, 2));
    await renderPage();
    await press("Busy");
    expect(screen.getByRole("status")).toHaveTextContent(/^Customers now see/);
    // Another device cleared it meanwhile.
    api.readSchedule.mockResolvedValue(foundValue(aSchedule({ liveStatusTag: "tag-5" })));
    await act(async () => fireEvent.focus(window));
    expect(screen.getByRole("status")).toHaveTextContent("");
  });
});

describe("clearing the status", () => {
  const current = () => aSchedule({ liveStatus: aStatus("BUSY", 0, 2), liveStatusTag: "tag-4" });

  it("D-A3: clears at the tag read, then reads the new tag, as a 204 names none", async () => {
    api.clearLiveStatus.mockResolvedValue({ status: "found", value: null });
    await renderPage(current());
    api.readSchedule.mockResolvedValue(foundValue(aSchedule({ liveStatusTag: "tag-5" })));
    await press("Clear live status");
    expect(api.clearLiveStatus).toHaveBeenCalledWith(
      { branchId: "branch-1", liveStatusTag: "tag-4" },
      PERSON,
    );
    expect(api.readSchedule).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("status")).toHaveTextContent("Live status cleared.");
    expect(screen.getByText("No live status set. Customers see your hours only.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Clear live status" })).toBeNull();
    // A set after it names the tag read after the clear.
    api.setLiveStatus.mockResolvedValue(setAnswer("BUSY", NOW, 2));
    await press("Busy");
    expect(api.setLiveStatus.mock.calls[0]![0]).toEqual({
      branchId: "branch-1",
      liveStatusTag: "tag-5",
    });
  });

  it("reads what changed after a 412", async () => {
    api.clearLiveStatus.mockResolvedValue({ status: "conflict" });
    await renderPage(current());
    api.readSchedule.mockResolvedValue(
      foundValue(aSchedule({ liveStatus: aStatus("AVAILABLE", 0, 1), liveStatusTag: "tag-6" })),
    );
    await press("Clear live status");
    expect(alert()).toHaveTextContent("The status was changed elsewhere. This is the latest.");
    expect(button("Available")).toHaveAttribute("aria-pressed", "true");
  });

  it("reads nothing again when the clear didn't reach the server", async () => {
    api.clearLiveStatus.mockResolvedValue({ status: "offline" });
    await renderPage(current());
    await press("Clear live status");
    expect(api.readSchedule).toHaveBeenCalledTimes(1);
    expect(alert()).toHaveTextContent(`We couldn't reach ${BRAND_NAME}.`);
    expect(button("Busy")).toHaveAttribute("aria-pressed", "true");
  });
});
