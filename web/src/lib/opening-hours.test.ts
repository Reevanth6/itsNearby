import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { openStateAt, type SpecialHours, type WeeklyHours } from "./opening-hours";

// ST-042 (architect review §11): the open-now cases the API's xUnit test reads too, so the port
// can't drift from OpeningHours (01 §4.6, PROV-05).
type SharedCase = {
  name: string;
  weekly: string;
  special: SpecialHours[];
  isBusinessClosed: boolean;
  now: string;
  openNow: boolean | null;
  nextChange: { at: string; isOpenAfter: boolean } | null;
};

// join, not new URL(..., import.meta.url): Vite rewrites that pattern (see
// app/no-root-layout.test.ts).
const casesPath = join(
  import.meta.dirname,
  "../../../backend/tests/fixtures/opening-hours-cases.json",
);
const cases = (JSON.parse(readFileSync(casesPath, "utf8")) as { cases: SharedCase[] }).cases;

/**
 * "every day OPENING 09:00-18:00; 5 OPENING 20:00-02:00": the day, the schedule kind, the times.
 */
function weeklyRows(weekly: string): WeeklyHours[] {
  return weekly
    .split(";")
    .map((rule) => rule.trim())
    .filter((rule) => rule.length > 0)
    .flatMap((rule) => {
      const isEveryDay = rule.startsWith("every day ");
      const words = (isEveryDay ? rule.slice("every day ".length) : rule).split(" ");
      const days = isEveryDay ? [1, 2, 3, 4, 5, 6, 7] : [Number(words[0])];
      const [scheduleKind, times] = isEveryDay ? [words[0], words[1]] : [words[1], words[2]];
      return days.map((dayOfWeek) => ({
        scheduleKind,
        dayOfWeek,
        opensAt: times.slice(0, 5),
        closesAt: times.slice(6),
      }));
    });
}

describe("open now (ST-042, 01 §4.6)", () => {
  it("reads every shared case", () => {
    // 20 cases at ST-042; a smaller file means a case was lost, not that a rule went away.
    expect(cases.length).toBeGreaterThanOrEqual(20);
  });

  it.each(cases.map((shared) => [shared.name, shared] as const))("%s", (_name, shared) => {
    const state = openStateAt(
      weeklyRows(shared.weekly),
      shared.special,
      new Date(shared.now),
      shared.isBusinessClosed,
    );

    expect({
      openNow: state.openNow,
      nextChange: state.nextChange && {
        at: state.nextChange.at.getTime(),
        isOpenAfter: state.nextChange.isOpenAfter,
      },
    }).toEqual({
      openNow: shared.openNow,
      nextChange: shared.nextChange && {
        at: new Date(shared.nextChange.at).getTime(),
        isOpenAfter: shared.nextChange.isOpenAfter,
      },
    });
  });

  it.each([
    ["no times", null, null],
    ["no closing time", "09:00", null],
  ])("adds no hours for a special row with %s", (_label, opensAt, closesAt) => {
    // ck_special_times sets both times on SPECIAL_HOURS; a row without them adds nothing (the API
    // does the same).
    const state = openStateAt(
      [{ scheduleKind: "OPENING", dayOfWeek: 1, opensAt: "09:00", closesAt: "18:00" }],
      [{ dateFrom: "2026-12-14", dateTo: "2026-12-14", kind: "SPECIAL_HOURS", opensAt, closesAt }],
      new Date("2026-12-14T10:00:00+05:30"),
      false,
    );

    expect(state.openNow).toBe(false);
  });
});
