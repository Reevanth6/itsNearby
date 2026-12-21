import { act, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { NewSpecialHours, SpecialHoursRow } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { click, signedIn } from "../branch-test-kit";
import type { BranchWrites } from "../useBranchWrites";
import {
  aSpecialRow,
  added,
  droppedWrites,
  GUARD,
  inShell,
  stubWrites,
  TODAY,
} from "./special-fixtures";
import { SpecialList } from "./SpecialList";

// ST-053 slice d, SCR-WP-07's holidays and special hours (design §36.3, §36.8 item 4; AC-d6;
// architect D-A1, D-A2; security S-71, S-72): the rows from today on, Delete with Undo, and End
// early for one that has started.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({
  usePathname: () => "/provider/b/business-1/branches/branch-1/hours",
}));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
const api = vi.hoisted(() => ({
  addSpecialHours:
    vi.fn<
      (
        branchId: string,
        row: NewSpecialHours,
        key: string,
        guard: CallGuard,
      ) => Promise<BranchOutcome<SpecialHoursRow>>
    >(),
  removeSpecialHours:
    vi.fn<(branchId: string, rowId: string, guard: CallGuard) => Promise<BranchOutcome<null>>>(),
}));
vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  ...api,
}));

const refresh = vi.fn<(guard: CallGuard) => Promise<void>>();
const onReload = vi.fn();

const christmas = aSpecialRow({ note: "Christmas" });
const started = aSpecialRow({
  id: "special-2",
  dateFrom: "2026-12-20",
  dateTo: "2026-12-23",
  kind: "SPECIAL_HOURS",
  opensAt: "09:00",
  closesAt: "13:00",
});

const list = (rows: SpecialHoursRow[], writes: BranchWrites = stubWrites()) =>
  inShell(
    <SpecialList
      branchId="branch-1"
      rows={rows}
      today={TODAY}
      writes={writes}
      refresh={refresh}
      onReload={onReload}
    />,
  );

const show = (rows: SpecialHoursRow[], writes?: BranchWrites) =>
  act(async () => render(list(rows, writes)));

const refused = (code: string): BranchOutcome<never> => ({ status: "refused", code });

beforeEach(() => {
  auth.session = signedIn();
  api.addSpecialHours.mockReset().mockResolvedValue(added(christmas));
  api.removeSpecialHours.mockReset().mockResolvedValue(added(null));
  refresh.mockReset().mockResolvedValue();
  onReload.mockReset();
});

describe("the holidays and special hours list", () => {
  it("says when there are none", async () => {
    await show([]);
    expect(screen.getByText("No holidays or special hours coming up.")).toBeInTheDocument();
  });

  it("S-71: isolates a right-to-left note, so the dates read as sent", async () => {
    await show([aSpecialRow({ note: "‮evil" })]);
    const item = screen.getByRole("listitem");
    const note = item.querySelector("bdi");
    expect(note?.textContent).toBe("‮evil");
    // Nothing but the note is inside the isolation: the dates and the kind stay outside it.
    expect(item.textContent?.indexOf("‮")).toBeGreaterThan(item.textContent!.indexOf("Closed"));
  });

  it("shows each row's dates, kind, hours and note, the note isolated (AC-d6, S-71)", async () => {
    const odd = aSpecialRow({ id: "special-3", dateFrom: "2026-12-30", dateTo: "2026-12-30" });
    const halfTimed = aSpecialRow({
      id: "special-4",
      dateFrom: "2026-12-31",
      dateTo: "2026-12-31",
      kind: "EMERGENCY_ONLY",
      opensAt: "09:00",
    });
    await show([christmas, started, { ...odd, kind: "SOMETHING_NEW" }, halfTimed]);
    const items = screen.getAllByRole("listitem");
    expect(items[0]).toHaveTextContent(/^25 Dec: Closed – Christmas/);
    expect(items[0]!.querySelector("bdi")).toHaveTextContent("Christmas");
    expect(items[1]).toHaveTextContent(/^20 Dec to 23 Dec: Special hours, 9:00.+1:00/);
    expect(items[1]!.querySelector("bdi")).toBeNull();
    expect(items[2]).toHaveTextContent(/^30 Dec: Changed hours/);
    expect(items[3]).toHaveTextContent(/^31 Dec: Emergency service only/);
    expect(items[3]).not.toHaveTextContent(",");
  });

  it("deletes a row from today on, reads again, and offers Undo (D-A1, D-A2)", async () => {
    await show([christmas]);
    await click("Delete 25 Dec");
    expect(api.removeSpecialHours).toHaveBeenCalledWith("branch-1", "special-1", GUARD);
    expect(refresh).toHaveBeenCalledWith(GUARD);
    expect(screen.getByRole("status")).toHaveTextContent("Deleted.");
    await click("Undo");
    const { dateFrom, dateTo, kind, opensAt, closesAt, note } = christmas;
    const row = { dateFrom, dateTo, kind, opensAt, closesAt, note };
    expect(api.addSpecialHours).toHaveBeenCalledWith("branch-1", row, expect.any(String), GUARD);
    expect(refresh).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("status")).toHaveTextContent("Added back.");
    expect(screen.queryByRole("button", { name: "Undo" })).toBeNull();
  });

  it("ends a row that has started early, with no Undo (S-72)", async () => {
    await show([started]);
    await click("End 20 Dec to 23 Dec early");
    expect(api.removeSpecialHours).toHaveBeenCalledWith("branch-1", "special-2", GUARD);
    expect(screen.getByRole("status")).toHaveTextContent("Ended. It no longer applies from today.");
    expect(screen.queryByRole("button", { name: "Undo" })).toBeNull();
  });

  it.each([
    ["gone (404)", { status: "not-found" } as const],
    ["already ended (409)", refused("conflict")],
  ])("counts a delete whose row is %s as done: a retry after a lost answer", async (_, sent) => {
    api.removeSpecialHours.mockResolvedValue(sent);
    await show([christmas]);
    await click("Delete 25 Dec");
    expect(refresh).toHaveBeenCalled();
    expect(screen.getByRole("status")).toHaveTextContent("Deleted.");
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("says why a delete did nothing, and reads nothing again", async () => {
    api.removeSpecialHours.mockResolvedValue(refused("something_else"));
    await show([christmas]);
    await click("Delete 25 Dec");
    expect(refresh).not.toHaveBeenCalled();
    expect(screen.getByRole("alert")).toBeInTheDocument();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
  });

  it("offers the latest after a delete refused for a change elsewhere (412)", async () => {
    api.removeSpecialHours.mockResolvedValue({ status: "conflict" });
    await show([christmas]);
    await click("Delete 25 Dec");
    await click("Reload the latest (your unsaved changes will be lost)");
    expect(onReload).toHaveBeenCalled();
  });

  it.each([
    ["an overlap added meanwhile", refused("conflict"), /overlaps a holiday/],
    ["the branch's limit", refused("special_hours_limit_reached"), /the most holidays/],
    ["no connection", { status: "offline" } as const, /./],
  ])("says when Undo is refused for %s, and reads nothing again", async (_, sent, line) => {
    await show([christmas]);
    await click("Delete 25 Dec");
    api.addSpecialHours.mockResolvedValue(sent);
    await click("Undo");
    expect(refresh).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("alert")).toHaveTextContent(line);
  });

  it("holds its buttons while a write is on its way", async () => {
    const view = await show([christmas]);
    await click("Delete 25 Dec");
    view.rerender(list([christmas], stubWrites("special")));
    expect(screen.getByRole("button", { name: "Undo" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Delete 25 Dec" })).toBeDisabled();
    view.rerender(list([christmas], stubWrites("status")));
    expect(screen.getByRole("button", { name: "Undo" })).toBeEnabled();
    expect(screen.getByRole("button", { name: "Delete 25 Dec" })).toBeDisabled();
  });

  it("does nothing with a write that never ran (another one sending, or page gone)", async () => {
    await show([christmas], droppedWrites);
    await click("Delete 25 Dec");
    expect(api.removeSpecialHours).not.toHaveBeenCalled();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(screen.queryByRole("alert")).toBeNull();
  });
});
