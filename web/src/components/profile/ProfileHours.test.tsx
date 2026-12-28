import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { PublicBranch } from "@/lib/profile-api";
import { ProfileHours } from "./ProfileHours";

// BUG-039 (PROV-05, 01 §4.6, 02 HoursBlock): emergency service and service hours, each apart from
// the opening hours, for customers and in the owner's preview, which draws the same block.

type Row = PublicBranch["hours"]["regular"][number];
const week = [1, 2, 3, 4, 5, 6, 7];
const rows = (scheduleKind: string, days: number[], opensAt: string, closesAt: string): Row[] =>
  days.map((dayOfWeek) => ({ scheduleKind, dayOfWeek, opensAt, closesAt }));
const opening = rows("OPENING", week, "09:00", "18:00");
const allDay = rows("EMERGENCY", week, "00:00", "24:00");

function show(...regular: Row[]) {
  const hours = { regular, special: [], openNow: null, nextChange: null };
  render(<ProfileHours locale="en" hours={hours} />);
}

/** The lines under a heading of their own. */
function linesUnder(name: string): (string | null)[] {
  const list = screen.getByRole("heading", { level: 3, name }).nextElementSibling as HTMLElement;
  return within(list)
    .getAllByRole("listitem")
    .map((line) => line.textContent);
}

describe("hours beside the opening hours", () => {
  it("shows emergency service of a whole week in one line", () => {
    show(...opening, ...allDay);

    expect(linesUnder("Emergency service")).toEqual(["Every day: Open 24 hours"]);
    // The week's own lines are still the opening hours alone.
    expect(screen.getAllByText("9:00 am – 6:00 pm")).toHaveLength(7);
  });

  it("puts days in a row with the same hours together, and leaves out days without any", () => {
    show(
      ...opening,
      ...rows("EMERGENCY", [2, 1, 3], "18:00", "24:00"),
      ...rows("EMERGENCY", [3], "06:00", "09:00"),
      ...rows("EMERGENCY", [6, 7], "00:00", "24:00"),
    );

    expect(linesUnder("Emergency service")).toEqual([
      "Monday – Tuesday: 6:00 pm – 12:00 am",
      "Wednesday: 6:00 am – 9:00 am, 6:00 pm – 12:00 am",
      "Saturday – Sunday: Open 24 hours",
    ]);
  });

  it("doesn't put days together over a day between them without hours", () => {
    show(...opening, ...rows("EMERGENCY", [1, 3], "18:00", "20:00"));

    expect(linesUnder("Emergency service")).toEqual([
      "Monday: 6:00 pm – 8:00 pm",
      "Wednesday: 6:00 pm – 8:00 pm",
    ]);
  });

  it("shows emergency service when no other hours are given", () => {
    show(...allDay);

    expect(screen.getByText("Hours not provided")).toBeVisible();
    expect(linesUnder("Emergency service")).toEqual(["Every day: Open 24 hours"]);
  });

  it("shows service hours of their own beside the opening hours", () => {
    show(...opening, ...rows("SERVICE", [1, 2, 3, 4, 5], "10:00", "16:00"));

    expect(linesUnder("Service hours")).toEqual(["Monday – Friday: 10:00 am – 4:00 pm"]);
    expect(screen.queryByRole("heading", { name: "Emergency service" })).toBeNull();
  });

  it("doesn't say service hours twice when they are the week's hours", () => {
    show(...rows("SERVICE", week, "08:00", "20:00"));

    expect(screen.getAllByText("8:00 am – 8:00 pm")).toHaveLength(7);
    expect(screen.queryByRole("heading", { level: 3 })).toBeNull();
  });
});
