import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { BranchSchedule, HoursAnswer, RegularHours } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { fieldErrors } from "@/test/field-errors";
import { aSchedule, hours } from "./hours-fixtures";
import { HoursPage } from "./HoursPage";
import { aBranch, aBusiness } from "../../fixtures";
import { ProviderLocaleProvider } from "../../ProviderLocale";
import { BusinessContext } from "../../useProviderBusiness";
import { click, PERSON, signedIn } from "../branch-test-kit";

// ST-053 slice d, the weekly grid (AC-d1 to AC-d5; design §36.2, §36.8; UX M6; architect m1,
// D-A1, D-A9): a day's choice and up to 3 ranges, the page's checks, the API's errors on the
// ranges they name, and a 412 read again to tell a lost answer from a change elsewhere.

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
}));
vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  ...api,
}));

const page = () => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <HoursPage branchId="branch-1" />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

const found = <T,>(value: T): BranchOutcome<T> => ({ status: "found", value });

async function renderPage(schedule = aSchedule()) {
  api.readSchedule.mockResolvedValue(found(schedule));
  return act(async () => render(page()));
}

const region = (name = "Opening hours") => screen.getByRole("region", { name });
const day = (name: string, kind = "Opening hours") =>
  within(region(kind)).getByRole("group", { name });
const range = (dayName: string, number: number) =>
  within(day(dayName)).getByRole("group", { name: `${dayName}, hours ${number}` });
const choose = (dayName: string, mode: string) =>
  act(async () => fireEvent.click(within(day(dayName)).getByLabelText(mode)));
const setTime = (dayName: string, number: number, label: string, value: string) =>
  act(async () =>
    fireEvent.change(within(range(dayName, number)).getByLabelText(label), {
      target: { value },
    }),
  );
const saveButton = (kind = "Opening hours") =>
  within(region(kind)).getByRole("button", { name: `Save ${kind}` });
const answer = (regularHours: RegularHours[], version = 4): BranchOutcome<HoursAnswer> =>
  found({ version, regularHours, specialHours: [] });
const CHANGED = "This was changed by someone else – reload to see the latest.";
const SAVED = [hours(1, "09:00", "18:00"), hours(2, "00:00", "24:00")];

beforeEach(() => {
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readSchedule.mockReset();
  api.setHours.mockReset();
});

afterEach(cleanup);

describe("a day of the weekly grid", () => {
  it("AC-d5: shows each day's choice as read, and saves nothing unchanged", async () => {
    await renderPage();
    expect(within(day("Monday")).getByLabelText("Set times")).toBeChecked();
    expect(within(day("Tuesday")).getByLabelText("Open 24 hours")).toBeChecked();
    expect(within(day("Wednesday")).getByLabelText("Closed")).toBeChecked();
    expect(within(range("Monday", 1)).getByLabelText("Opens")).toHaveValue("09:00");
    expect(within(range("Monday", 1)).getByText("9:00 am – 6:00 pm")).toBeVisible();
    expect(saveButton()).toBeDisabled();
    await choose("Wednesday", "Open 24 hours");
    expect(saveButton()).toBeEnabled();
    // Back to what was read: nothing to save.
    await choose("Wednesday", "Closed");
    expect(saveButton()).toBeDisabled();
  });

  it("starts a closed day's times with one empty range, named by its number", async () => {
    await renderPage();
    await choose("Wednesday", "Set times");
    expect(within(range("Wednesday", 1)).getByLabelText("Opens")).toHaveValue("");
    expect(
      within(range("Wednesday", 1)).getByRole("button", { name: "Remove Wednesday, hours 1" }),
    ).toBeVisible();
    await click("Remove Wednesday, hours 1");
    expect(within(day("Wednesday")).queryByRole("group")).toBeNull();
  });

  it("adds up to 3 ranges a day, then says why it can't add more", async () => {
    await renderPage();
    const add = () => within(day("Monday")).getByRole("button", { name: "Add hours for Monday" });
    await act(async () => fireEvent.click(add()));
    expect(add()).toBeEnabled();
    await act(async () => fireEvent.click(add()));
    expect(add()).toBeDisabled();
    expect(add()).toHaveAccessibleDescription("A day can have up to 3 sets of hours.");
    await click("Remove Monday 9:00 am – 6:00 pm");
    expect(add()).toBeEnabled();
    expect(add()).not.toHaveAccessibleDescription();
  });

  it("AC-d2: says an overnight close is the next day, and shows 24:00 as 00:00", async () => {
    await renderPage(aSchedule({ regularHours: [hours(1, "18:00", "24:00")] }));
    expect(within(range("Monday", 1)).getByLabelText("Closes")).toHaveValue("00:00");
    expect(within(range("Monday", 1)).getByText("6:00 pm – 12:00 am")).toBeVisible();
    await setTime("Monday", 1, "Closes", "02:00");
    expect(within(range("Monday", 1)).getByText("6:00 pm – 2:00 am next day")).toBeVisible();
    await setTime("Monday", 1, "Opens", "08:00");
    expect(within(range("Monday", 1)).getByText("8:00 am – 2:00 am next day")).toBeVisible();
  });
});

describe("copying Monday", () => {
  it("AC-d1: copies Monday to Tuesday–Friday, and Undo puts the week back", async () => {
    await renderPage();
    await click("Copy Monday to Tuesday–Friday");
    expect(screen.getByText("Monday's hours copied to Tuesday–Friday.")).toBeVisible();
    for (const name of ["Tuesday", "Friday"])
      expect(within(range(name, 1)).getByLabelText("Opens")).toHaveValue("09:00");
    expect(within(day("Saturday")).getByLabelText("Closed")).toBeChecked();
    await click("Undo");
    expect(within(day("Tuesday")).getByLabelText("Open 24 hours")).toBeChecked();
    expect(screen.queryByText("Monday's hours copied to Tuesday–Friday.")).toBeNull();
    expect(saveButton()).toBeDisabled();
  });

  it("AC-d1: copies Monday to every day", async () => {
    await renderPage();
    await click("Copy Monday to all days");
    expect(screen.getByText("Monday's hours copied to all days.")).toBeVisible();
    expect(within(range("Sunday", 1)).getByLabelText("Closes")).toHaveValue("18:00");
  });
});

/** Not an alert, which is read again each time a line leaves it (BUG-050). */
const problemSummary = () =>
  within(region()).getByRole("group", { name: "Fix these before saving:" });

describe("the page's checks", () => {
  it("AC-d3: sends nothing with a range unfinished, and the summary takes the focus", async () => {
    await renderPage();
    await choose("Wednesday", "Set times");
    await click("Save Opening hours");
    expect(api.setHours).not.toHaveBeenCalled();
    const summary = problemSummary();
    expect(summary).toHaveFocus();
    const link = within(summary).getByRole("link", {
      name: "Wednesday: Choose both an opening and a closing time.",
    });
    expect(link).toHaveAttribute("href", "#hours-OPENING-2-0");
    const opens = within(range("Wednesday", 1)).getByLabelText("Opens");
    expect(opens).toHaveAttribute("id", "hours-OPENING-2-0");
    expect(opens).toHaveAttribute("aria-invalid", "true");
    expect(opens).toHaveAccessibleDescription("Choose both an opening and a closing time.");
    expect(within(range("Monday", 1)).getByLabelText("Opens")).not.toHaveAttribute("aria-invalid");

    // BUG-050: the message and its line in the summary go when both times are there.
    fireEvent.change(opens, { target: { value: "09:00" } });
    expect(fieldErrors()).toEqual(["Choose both an opening and a closing time."]);
    fireEvent.change(within(range("Wednesday", 1)).getByLabelText("Closes"), {
      target: { value: "18:00" },
    });
    expect(fieldErrors()).toEqual([]);
    expect(summary).not.toBeInTheDocument();
  });

  it("AC-d3: names the range another overlaps", async () => {
    await renderPage();
    await act(async () =>
      fireEvent.click(within(day("Monday")).getByRole("button", { name: "Add hours for Monday" })),
    );
    await setTime("Monday", 2, "Opens", "10:00");
    await setTime("Monday", 2, "Closes", "12:00");
    await click("Save Opening hours");
    expect(
      within(range("Monday", 2)).getByText("These hours overlap Monday 9:00 am – 6:00 pm."),
    ).toBeVisible();
    // Fixed, the next try sends, and the summary goes.
    await setTime("Monday", 2, "Opens", "19:00");
    await setTime("Monday", 2, "Closes", "21:00");
    api.setHours.mockResolvedValue(answer(SAVED));
    await click("Save Opening hours");
    expect(api.setHours).toHaveBeenCalledTimes(1);
    expect(within(region()).queryByRole("alert")).toBeNull();
  });
});

describe("saving a kind's week", () => {
  it("m1: sends this kind's draft and the other kinds as read, at the version read", async () => {
    const service = hours(3, "10:00", "12:00", "SERVICE");
    await renderPage(aSchedule({ regularHours: [...SAVED, service] }));
    await choose("Wednesday", "Open 24 hours");
    api.setHours.mockResolvedValue(answer([...SAVED, hours(3, "00:00", "24:00"), service]));
    await click("Save Opening hours");
    expect(api.setHours).toHaveBeenCalledWith(
      { id: "branch-1", version: 3 },
      [...SAVED, hours(3, "00:00", "24:00"), service],
      PERSON,
    );
    expect(within(region()).getByText("Saved")).toBeVisible();
    expect(within(day("Wednesday")).getByLabelText("Open 24 hours")).toBeChecked();
    expect(saveButton()).toBeDisabled();
    // The next save names the answer's version; a change clears "Saved".
    await choose("Thursday", "Open 24 hours");
    expect(within(region()).queryByText("Saved")).toBeNull();
    await click("Save Opening hours");
    expect(api.setHours).toHaveBeenLastCalledWith(
      { id: "branch-1", version: 4 },
      expect.any(Array),
      PERSON,
    );
  });

  it("AC-d4: puts the API's errors on the ranges they name, the rest in the summary", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    api.setHours.mockResolvedValue({
      status: "invalid",
      fields: [
        { field: "regular[0]", code: "overlap" },
        { field: "regular[0]", code: "invalid_time" },
        { field: "regular[1]", code: "empty_interval" },
        { field: "regular[2]", code: "too_many_intervals" },
        { field: "regular", code: "invalid_kind" },
      ],
    });
    await click("Save Opening hours");
    const summary = problemSummary();
    expect(summary).toHaveFocus();
    expect(within(range("Monday", 1)).getByText("These hours overlap other hours.")).toBeVisible();
    expect(
      within(summary).getByText("Tuesday: Opening and closing times can't be the same."),
    ).toBeVisible();
    expect(
      within(summary).getByText("Wednesday: A day can have up to 3 sets of hours."),
    ).toBeVisible();
    expect(
      within(summary).getByText("The hours couldn't be saved. Check them and try again."),
    ).toBeVisible();
  });

  it("AC-d4: says a time the API refused, and an error on no row only in the summary", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    api.setHours.mockResolvedValue({
      status: "invalid",
      fields: [
        { field: "regular[0]", code: "invalid_time" },
        { field: "regular[9]", code: "overlap" },
      ],
    });
    await click("Save Opening hours");
    expect(
      within(range("Monday", 1)).getByText("These hours couldn't be saved. Check the times."),
    ).toBeVisible();
    expect(
      within(region()).getByText("The hours couldn't be saved. Check them and try again."),
    ).toBeVisible();
  });

  it("says a refusal that names no field, with the draft kept", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    api.setHours.mockResolvedValue({ status: "invalid", fields: [] });
    await click("Save Opening hours");
    expect(within(region()).getByText("Something went wrong. Try again.")).toBeVisible();
    expect(within(day("Wednesday")).getByLabelText("Open 24 hours")).toBeChecked();
  });

  it("one write at a time: another kind's save waits for this one", async () => {
    await renderPage(
      aSchedule({ regularHours: [...SAVED, hours(3, "10:00", "12:00", "SERVICE")] }),
    );
    let answerSave: (outcome: BranchOutcome<HoursAnswer>) => void = () => {};
    api.setHours.mockReturnValue(new Promise((resolve) => (answerSave = resolve)));
    await choose("Wednesday", "Open 24 hours");
    await choose("Monday", "Closed");
    const service = day("Monday", "Service hours");
    await act(async () => fireEvent.click(within(service).getByLabelText("Open 24 hours")));
    await click("Copy Monday to Tuesday–Friday", region());
    await act(async () => fireEvent.click(saveButton()));
    expect(saveButton()).toBeDisabled();
    expect(saveButton()).toHaveAttribute("aria-busy", "true");
    expect(within(day("Monday")).getByLabelText("Closed")).toBeDisabled();
    expect(
      within(region()).getByRole("button", { name: "Copy Monday to all days" }),
    ).toBeDisabled();
    // An Undo mid-save would write a draft the save's answer then drops (architect, main's d code).
    expect(within(region()).getByRole("button", { name: "Undo" })).toBeDisabled();
    await act(async () => fireEvent.click(saveButton("Service hours")));
    expect(api.setHours).toHaveBeenCalledTimes(1);
    await act(async () =>
      answerSave(answer([hours(2, "00:00", "24:00"), hours(3, "00:00", "24:00")])),
    );
    expect(within(region()).getByText("Saved")).toBeVisible();
    expect(within(region("Service hours")).queryByText("Saved")).toBeNull();
  });

  it("says a save that didn't reach the server", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    api.setHours.mockResolvedValue({ status: "offline" });
    await click("Save Opening hours");
    expect(
      within(region()).getByText(
        `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`,
      ),
    ).toBeVisible();
  });
});

describe("a save refused for a change elsewhere (412)", () => {
  it("D-A9: counts a save whose answer was lost as saved, as the read shows it held", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    const held = aSchedule({ version: 5, regularHours: [...SAVED, hours(3, "00:00", "24:00")] });
    api.setHours.mockResolvedValue({ status: "conflict" });
    api.readSchedule.mockResolvedValue(found(held));
    await click("Save Opening hours");
    expect(api.readSchedule).toHaveBeenLastCalledWith("branch-1", PERSON);
    expect(within(region()).getByText("Saved")).toBeVisible();
    expect(within(region()).queryByRole("alert")).toBeNull();
    expect(saveButton()).toBeDisabled();
  });

  it("D-A1: keeps a draft over hours changed elsewhere, flagged; Reload clears it", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    const elsewhere = aSchedule({ version: 5, regularHours: [hours(1, "10:00", "18:00")] });
    api.setHours.mockResolvedValue({ status: "conflict" });
    api.readSchedule.mockResolvedValue(found(elsewhere));
    await click("Save Opening hours");
    expect(within(region()).getByText(CHANGED)).toBeVisible();
    expect(within(day("Wednesday")).getByLabelText("Open 24 hours")).toBeChecked();
    const stale = within(region()).getAllByRole("alert");
    expect(stale.map((line) => line.textContent)).toContain(
      "Someone else changed this branch while you were editing this section. Save to replace it " +
        "with what you typed, or reload to see theirs.",
    );
    await click("Reload the latest (your unsaved changes will be lost)");
    expect(api.readSchedule).toHaveBeenCalledTimes(3);
    expect(within(region()).queryByText(CHANGED)).toBeNull();
  });

  it("says the conflict when the read after it fails, leaving the page as it was", async () => {
    await renderPage();
    await choose("Wednesday", "Open 24 hours");
    api.setHours.mockResolvedValue({ status: "conflict" });
    api.readSchedule.mockResolvedValue({ status: "unavailable" });
    await click("Save Opening hours");
    expect(within(region()).getByText(CHANGED)).toBeVisible();
    expect(within(region()).getAllByRole("alert")).toHaveLength(1);
  });
});
