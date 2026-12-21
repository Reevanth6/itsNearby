import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { NewSpecialHours, SpecialHoursRow } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { click, signedIn, type } from "../branch-test-kit";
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
import { SpecialAddForm } from "./SpecialAddForm";

// ST-053 slice d, adding a holiday or special hours (design §36.3, §36.8 items 5–7; AC-d6, AC-d7,
// AC-d8; q12; security S-67, S-68, S-70): this branch first, then the others chosen, one write,
// a result for each and "Try again" for those worth it.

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
}));
vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  ...api,
}));

const refresh = vi.fn<(guard: CallGuard) => Promise<void>>();
const CURRENT = { id: "branch-1", name: "Jayanagar" };
const OTHERS = [
  { id: "branch-2", name: "Indiranagar" },
  { id: "branch-3", name: "Koramangala" },
];
const NOTE = "Note for customers (optional)";
const ROW = {
  dateFrom: "2026-12-25",
  dateTo: "2026-12-25",
  kind: "CLOSED",
  opensAt: null,
  closesAt: null,
  note: null,
};

const form = (writes: BranchWrites = stubWrites(), others = OTHERS, otherCount = others.length) =>
  inShell(
    <SpecialAddForm
      current={CURRENT}
      others={others}
      otherCount={otherCount}
      today={TODAY}
      writes={writes}
      refresh={refresh}
    />,
  );

const show = (writes?: BranchWrites, others?: typeof OTHERS, otherCount?: number) =>
  act(async () => render(form(writes, others, otherCount)));

const input = (label: string) => screen.getByLabelText(label) as HTMLInputElement;
const fillDates = () => {
  type("From", "2026-12-25");
  type("To", "2026-12-25");
};
const answers = (byBranch: Record<string, BranchOutcome<SpecialHoursRow>>) =>
  api.addSpecialHours.mockImplementation((branchId) => Promise.resolve(byBranch[branchId]!));
const keyOf = (call: number) => api.addSpecialHours.mock.calls[call]![2];
const offline = { status: "offline" } as const;
const overlap = { status: "refused", code: "conflict" } as const;

beforeEach(() => {
  auth.session = signedIn();
  api.addSpecialHours.mockReset().mockResolvedValue(added(aSpecialRow()));
  refresh.mockReset().mockResolvedValue();
});

describe("the add form's fields", () => {
  it("bounds the dates to a year from today, and the note to one line of 200 (N4)", async () => {
    await show();
    expect(input("From")).toHaveAttribute("type", "date");
    expect(input("From")).toHaveAttribute("min", TODAY);
    expect(input("To")).toHaveAttribute("min", TODAY);
    expect(input("To")).toHaveAttribute("max", "2027-12-21");
    expect(input(NOTE)).toHaveAttribute("maxLength", "200");
    expect(input(NOTE)).toHaveAccessibleDescription(
      "One line, up to 200 characters. No phone numbers, emails or links.",
    );
  });

  it("asks for times for anything but a closure", async () => {
    await show();
    expect(screen.getByRole("radio", { name: "Closed" })).toBeChecked();
    expect(screen.queryByLabelText("Opens")).toBeNull();
    fireEvent.click(screen.getByRole("radio", { name: "Emergency service only" }));
    expect(input("Opens")).toHaveAttribute("type", "time");
    expect(input("Closes")).toHaveAttribute("type", "time");
  });

  it("shows its own problems, focuses the first, and sends nothing", async () => {
    await show();
    fireEvent.click(screen.getByRole("radio", { name: "Special hours" }));
    await click("Add");
    expect(api.addSpecialHours).not.toHaveBeenCalled();
    expect(input("From")).toHaveAccessibleDescription("Choose a date.");
    expect(input("Opens")).toHaveAccessibleDescription("Choose a time.");
    expect(input("From")).toHaveFocus();
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("offers no other branches when the business has none", async () => {
    await show(stubWrites(), []);
    expect(screen.queryByRole("checkbox")).toBeNull();
  });

  it("holds every field while its write is on its way", async () => {
    await show(stubWrites("special-add"));
    expect(input("From")).toBeDisabled();
    expect(screen.getByRole("radio", { name: "Closed" })).toBeDisabled();
    expect(screen.getByRole("checkbox")).toBeDisabled();
    expect(screen.getByRole("button", { name: "Add" })).toHaveAttribute("aria-busy", "true");
  });
});

describe("adding to this branch", () => {
  it("adds, reads the schedule again, reports with the focus, and empties the form", async () => {
    await show();
    fireEvent.click(screen.getByRole("radio", { name: "Special hours" }));
    fillDates();
    type("Opens", "10:00");
    type("Closes", "14:00");
    type(NOTE, "  Short day  ");
    await click("Add");
    const row = { ...ROW, kind: "SPECIAL_HOURS", opensAt: "10:00", closesAt: "14:00" };
    expect(api.addSpecialHours).toHaveBeenCalledOnce();
    expect(api.addSpecialHours).toHaveBeenCalledWith(
      "branch-1",
      { ...row, note: "Short day" },
      expect.any(String),
      GUARD,
    );
    expect(refresh).toHaveBeenCalledWith(GUARD);
    expect(screen.getByRole("heading", { name: "What was added" })).toHaveFocus();
    expect(screen.getByRole("status")).toHaveTextContent("Added to this branch.");
    expect(input("From")).toHaveValue("");
    expect(screen.getByRole("radio", { name: "Special hours" })).toBeChecked();
  });

  it("shows the API's problems under their fields: contacts in the note (DEC-032)", async () => {
    answers({
      "branch-1": {
        status: "invalid",
        fields: [
          { field: "note", code: "contact_details_not_allowed" },
          { field: "regular", code: "something" },
        ],
      },
    });
    await show();
    fillDates();
    type(NOTE, "Call 98450 00000");
    await click("Add");
    expect(input(NOTE)).toHaveAccessibleDescription(
      expect.stringContaining("Remove phone numbers, emails and links from the note."),
    );
    expect(input("From")).toHaveAccessibleDescription("This couldn't be added. Check the details.");
    expect(refresh).not.toHaveBeenCalled();
    expect(screen.getByRole("status")).toHaveTextContent(
      "Not added to this branch: Check the details.",
    );
    expect(screen.queryByRole("button", { name: "Try again for these" })).toBeNull();
  });

  it("keeps a lost answer's key for the same row, and drops it on a change (S-68)", async () => {
    answers({ "branch-1": offline });
    await show();
    fillDates();
    await click("Add");
    await click("Add");
    expect(keyOf(1)).toBe(keyOf(0));
    expect(refresh).not.toHaveBeenCalled();
    type(NOTE, "Back soon");
    type(NOTE, "");
    await click("Add");
    expect(keyOf(2)).not.toBe(keyOf(0));
    expect(input("From")).toHaveValue("2026-12-25");
  });

  it("does nothing with a write that never ran", async () => {
    await show(droppedWrites);
    fillDates();
    await click("Add");
    expect(api.addSpecialHours).not.toHaveBeenCalled();
    expect(screen.queryByRole("status")).toBeNull();
  });
});

describe("adding to other branches too (AC-d7, AC-d8, q12)", () => {
  const chooseOthers = () =>
    fireEvent.click(screen.getByRole("checkbox", { name: "Your other branches" }));

  it("says when the other branches were cut to the first 50 (S-70)", async () => {
    await show(undefined, OTHERS, 52);
    chooseOthers();
    expect(screen.getByText("Showing the first 2 of your 52 other branches.")).toBeVisible();
  });

  it("ticks every other branch once chosen, and names the count on the button", async () => {
    await show();
    expect(screen.getByRole("button", { name: "Add" })).toBeInTheDocument();
    chooseOthers();
    expect(screen.getByRole("group", { name: "Also add to" })).toBeInTheDocument();
    expect(screen.getByRole("checkbox", { name: "Indiranagar" })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: "Koramangala" })).toBeChecked();
    expect(screen.getByRole("button", { name: "Add to 3 branches" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("checkbox", { name: "Koramangala" }));
    expect(screen.getByRole("checkbox", { name: "Koramangala" })).not.toBeChecked();
    expect(screen.getByRole("button", { name: "Add to 2 branches" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("checkbox", { name: "Koramangala" }));
    expect(screen.getByRole("button", { name: "Add to 3 branches" })).toBeInTheDocument();
    chooseOthers();
    expect(screen.queryByRole("group", { name: "Also add to" })).toBeNull();
  });

  it("sends only to the branches ticked, this one first, under one write", async () => {
    const writes = stubWrites();
    const run = vi.spyOn(writes, "run");
    await show(writes);
    chooseOthers();
    fireEvent.click(screen.getByRole("checkbox", { name: "Indiranagar" }));
    fillDates();
    await click("Add to 2 branches");
    expect(run).toHaveBeenCalledOnce();
    expect(api.addSpecialHours.mock.calls.map((call) => call[0])).toEqual(["branch-1", "branch-3"]);
    expect(screen.getByRole("status")).toHaveTextContent("Added to all 1 other branches.");
  });

  it("S-73: takes back 'Try again' once the form changes, so the old row isn't sent", async () => {
    answers({ "branch-1": added(aSpecialRow()), "branch-2": offline, "branch-3": offline });
    await show();
    chooseOthers();
    fillDates();
    await click("Add to 3 branches");
    expect(screen.getByRole("button", { name: "Try again for these" })).toBeEnabled();
    fireEvent.change(input("Note for customers (optional)"), { target: { value: "Closed" } });
    expect(screen.queryByRole("button", { name: "Try again for these" })).toBeNull();
  });

  it("reports each, links an overlap, and retries those worth it with the same keys", async () => {
    answers({ "branch-1": added(aSpecialRow()), "branch-2": overlap, "branch-3": offline });
    await show();
    chooseOthers();
    fillDates();
    await click("Add to 3 branches");
    const status = screen.getByRole("status");
    expect(status).toHaveTextContent("Added to this branch.");
    expect(status).toHaveTextContent("Not added to your other branches.");
    expect(status).toHaveTextContent("Indiranagar: It overlaps a holiday or special hours");
    expect(status).toHaveTextContent("Koramangala: We couldn't reach the server.");
    expect(screen.getByRole("link", { name: "View Indiranagar" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-2/hours",
    );
    expect(screen.queryByRole("link", { name: "View Koramangala" })).toBeNull();
    expect(input("From")).toHaveValue("2026-12-25");
    expect(refresh).toHaveBeenCalledOnce();
    const firstKeys = [keyOf(1), keyOf(2)];
    answers({ "branch-2": added(aSpecialRow()), "branch-3": added(aSpecialRow()) });
    await click("Try again for these");
    expect(api.addSpecialHours.mock.calls.slice(3).map((call) => call[0])).toEqual([
      "branch-2",
      "branch-3",
    ]);
    expect(keyOf(3)).not.toBe(firstKeys[0]);
    expect(keyOf(4)).toBe(firstKeys[1]);
    expect(screen.getByRole("status")).not.toHaveTextContent("this branch");
    expect(screen.getByRole("status")).toHaveTextContent("Added to all 2 other branches.");
    expect(screen.queryByRole("button", { name: "Try again for these" })).toBeNull();
  });

  it("says how many of the others were added", async () => {
    answers({
      "branch-1": added(aSpecialRow()),
      "branch-2": added(aSpecialRow()),
      "branch-3": overlap,
    });
    await show();
    chooseOthers();
    fillDates();
    await click("Add to 3 branches");
    expect(screen.getByRole("status")).toHaveTextContent("Added to 1 of 2 other branches.");
  });

  it("keeps a retry's refusal off this branch's fields", async () => {
    answers({
      "branch-1": added(aSpecialRow()),
      "branch-2": added(aSpecialRow()),
      "branch-3": offline,
    });
    await show();
    chooseOthers();
    fillDates();
    await click("Add to 3 branches");
    answers({ "branch-3": { status: "invalid", fields: [{ field: "note", code: "x" }] } });
    await click("Try again for these");
    expect(input(NOTE)).not.toHaveAttribute("aria-invalid", "true");
    expect(screen.getByRole("status")).toHaveTextContent("Koramangala: Check the details.");
  });

  it("holds Try again while a write is on its way", async () => {
    answers({ "branch-1": added(aSpecialRow()), "branch-2": offline, "branch-3": offline });
    const view = await show();
    chooseOthers();
    fillDates();
    await click("Add to 3 branches");
    view.rerender(form(stubWrites("special-add")));
    expect(screen.getByRole("button", { name: "Try again for these" })).toBeDisabled();
  });
});
