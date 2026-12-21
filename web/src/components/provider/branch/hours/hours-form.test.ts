import { describe, expect, it } from "vitest";
import type { RegularHours } from "@/lib/branch-hours-api";
import {
  apiProblems,
  copyDay,
  emptyRange,
  hasKind,
  hoursBody,
  isOvernight,
  isSameWeek,
  problemKey,
  weekOf,
  weekProblems,
  withMode,
  type DayDraft,
  type WeekDraft,
} from "./hours-form";

// ST-053 slice d (design §36.2; AC-d1 to AC-d5; UX M6): the weekly grid's drafts, and the checks
// that mirror the API's BranchHoursRules.

const closed: DayDraft = { mode: "closed", ranges: [] };
const times = (...ranges: [string, string][]): DayDraft => ({
  mode: "times",
  ranges: ranges.map(([opensAt, closesAt]) => ({ opensAt, closesAt })),
});
/** A week closed but for the given days (0 is Monday). */
const week = (days: Record<number, DayDraft>): WeekDraft =>
  Array.from({ length: 7 }, (_, day) => days[day] ?? closed);
const row = (dayOfWeek: number, opensAt: string, closesAt: string, kind = "OPENING") => ({
  scheduleKind: kind,
  dayOfWeek,
  opensAt,
  closesAt,
});

describe("weekOf", () => {
  it("reads a kind's days: none closed, a whole day as 24 hours, the rest as times", () => {
    const regular: RegularHours[] = [
      row(1, "09:00", "13:00"),
      row(1, "14:00", "18:00"),
      row(2, "00:00", "24:00"),
      row(3, "00:00", "12:00"),
      row(4, "09:00", "24:00"),
      row(1, "08:00", "10:00", "SERVICE"),
    ];
    const opening = weekOf(regular, "OPENING");
    expect(opening[0]).toEqual(times(["09:00", "13:00"], ["14:00", "18:00"]));
    expect(opening[1]).toEqual({ mode: "allDay", ranges: [] });
    expect(opening[2]).toEqual(times(["00:00", "12:00"]));
    expect(opening[3]).toEqual(times(["09:00", "24:00"]));
    expect(opening[4]).toEqual(closed);
    expect(weekOf(regular, "SERVICE")[0]).toEqual(times(["08:00", "10:00"]));
  });

  it("reads two ranges that make a whole day as times, not 24 hours", () => {
    const regular = [row(1, "00:00", "24:00"), row(1, "00:00", "24:00")];
    expect(weekOf(regular, "OPENING")[0]?.mode).toBe("times");
  });
});

describe("hasKind", () => {
  it("tells a kind with a range from one without", () => {
    expect(hasKind([row(1, "09:00", "10:00", "SERVICE")], "SERVICE")).toBe(true);
    expect(hasKind([row(1, "09:00", "10:00", "SERVICE")], "EMERGENCY")).toBe(false);
  });
});

describe("copyDay (AC-d1)", () => {
  it("copies Monday's choice and ranges to the chosen days only, as copies", () => {
    const monday = times(["09:00", "18:00"]);
    const copied = copyDay(week({ 0: monday, 5: times(["10:00", "11:00"]) }), 0, [1, 2]);
    expect(copied[1]).toEqual(monday);
    expect(copied[2]).toEqual(monday);
    expect(copied[1]?.ranges[0]).not.toBe(monday.ranges[0]);
    expect(copied[3]).toEqual(closed);
    expect(copied[5]).toEqual(times(["10:00", "11:00"]));
  });
});

describe("withMode", () => {
  it("starts times with one empty range, and keeps ranges it had", () => {
    expect(withMode(closed, "times")).toEqual({ mode: "times", ranges: [emptyRange()] });
    const day = times(["09:00", "10:00"]);
    expect(withMode({ ...day, mode: "closed" }, "times")).toEqual(day);
    expect(withMode(day, "allDay")).toEqual({ mode: "allDay", ranges: day.ranges });
  });
});

describe("isSameWeek", () => {
  it("compares what would be saved, not how it is held", () => {
    const monday = times(["09:00", "10:00"]);
    expect(isSameWeek(week({ 0: monday }), week({ 0: monday }))).toBe(true);
    expect(isSameWeek(week({ 0: { mode: "closed", ranges: monday.ranges } }), week({}))).toBe(true);
    expect(isSameWeek(week({ 0: monday }), week({ 1: monday }))).toBe(false);
  });
});

describe("weekProblems (AC-d2, AC-d3, M6)", () => {
  it("finds none in a valid week, and ignores ranges of a day not set to times", () => {
    const day = times(["09:00", "13:00"], ["13:00", "18:00"]);
    expect(weekProblems(week({ 0: day, 1: day }))).toEqual({});
    expect(weekProblems(week({ 0: { mode: "closed", ranges: [emptyRange()] } }))).toEqual({});
  });

  it("says a range missing a time is incomplete", () => {
    expect(weekProblems(week({ 2: times(["", "10:00"], ["09:00", ""]) }))).toEqual({
      [problemKey(2, 0)]: { code: "incomplete" },
      [problemKey(2, 1)]: { code: "incomplete" },
    });
  });

  it("says a time out of HH:mm is invalid, and takes 24:00 only as a close", () => {
    expect(weekProblems(week({ 0: times(["24:00", "10:00"]) }))).toEqual({
      "0:0": { code: "invalid" },
    });
    expect(weekProblems(week({ 0: times(["09:00", "25:00"]) }))).toEqual({
      "0:0": { code: "invalid" },
    });
    expect(weekProblems(week({ 0: times(["09:00", "24:00"]) }))).toEqual({});
  });

  it("says the same open and close is sameTime", () => {
    expect(weekProblems(week({ 0: times(["09:00", "09:00"]) }))).toEqual({
      "0:0": { code: "sameTime" },
    });
  });

  it("says a fourth range in a day is tooMany", () => {
    const day = times(
      ["01:00", "02:00"],
      ["03:00", "04:00"],
      ["05:00", "06:00"],
      ["07:00", "08:00"],
    );
    expect(weekProblems(week({ 0: day }))).toEqual({ "0:3": { code: "tooMany" } });
  });

  it("names the earlier range a range overlaps, on the same day", () => {
    expect(weekProblems(week({ 0: times(["09:00", "13:00"], ["12:00", "15:00"]) }))).toEqual({
      "0:1": {
        code: "overlap",
        with: { dayOfWeek: 1, range: { opensAt: "09:00", closesAt: "13:00" } },
      },
    });
  });

  it("runs an overnight range into the next day (AC-d2)", () => {
    const problems = weekProblems(
      week({ 0: times(["20:00", "02:00"]), 1: times(["01:00", "05:00"]) }),
    );
    expect(problems).toEqual({
      "1:0": {
        code: "overlap",
        with: { dayOfWeek: 1, range: { opensAt: "20:00", closesAt: "02:00" } },
      },
    });
    // Touching ranges don't overlap.
    expect(
      weekProblems(week({ 0: times(["20:00", "02:00"]), 1: times(["02:00", "05:00"]) })),
    ).toEqual({});
  });

  it("runs Sunday's overnight range into Monday, on the week's circle", () => {
    const problems = weekProblems(
      week({ 0: times(["01:00", "05:00"]), 6: times(["22:00", "03:00"]) }),
    );
    expect(problems).toEqual({
      "6:0": {
        code: "overlap",
        with: { dayOfWeek: 1, range: { opensAt: "01:00", closesAt: "05:00" } },
      },
    });
    expect(
      weekProblems(week({ 0: times(["03:00", "05:00"]), 6: times(["22:00", "03:00"]) })),
    ).toEqual({});
  });

  it("takes a close at the open time of a later range as no overlap with a 24:00 close", () => {
    expect(
      weekProblems(week({ 0: times(["18:00", "24:00"]), 1: times(["00:00", "02:00"]) })),
    ).toEqual({});
  });
});

describe("isOvernight", () => {
  it("is a close at or before the open, but never a 24:00 close", () => {
    expect(isOvernight({ opensAt: "20:00", closesAt: "02:00" })).toBe(true);
    expect(isOvernight({ opensAt: "09:00", closesAt: "09:00" })).toBe(true);
    expect(isOvernight({ opensAt: "09:00", closesAt: "24:00" })).toBe(false);
    expect(isOvernight({ opensAt: "09:00", closesAt: "18:00" })).toBe(false);
  });
});

describe("hoursBody (AC-d4, AC-d5)", () => {
  it("sends this kind's draft and other kinds as read, each range naming its origin", () => {
    const saved = [row(1, "07:00", "08:00"), row(2, "10:00", "11:00", "SERVICE")];
    const draft = week({
      0: { mode: "allDay", ranges: [] },
      2: times(["09:00", "10:00"], ["11:00", "12:00"]),
    });
    expect(hoursBody(draft, "OPENING", saved)).toEqual({
      regular: [
        row(1, "00:00", "24:00"),
        row(3, "09:00", "10:00"),
        row(3, "11:00", "12:00"),
        row(2, "10:00", "11:00", "SERVICE"),
      ],
      origins: ["0:0", "2:0", "2:1", null],
    });
  });
});

describe("apiProblems (AC-d4)", () => {
  const origins = ["0:0", "2:0", null];

  it.each([
    ["empty_interval", "sameTime"],
    ["too_many_intervals", "tooMany"],
    ["overlap", "overlapsAnother"],
    ["invalid_time", "invalid"],
  ])("lands %s on the range it names, as %s", (code, expected) => {
    expect(apiProblems([{ field: "regular[1]", code }], origins)).toEqual({
      ranges: { "2:0": { code: expected } },
      isOtherwise: false,
    });
  });

  it("keeps the first problem of a range", () => {
    const fields = [
      { field: "regular[0]", code: "overlap" },
      { field: "regular[0]", code: "invalid_day" },
    ];
    expect(apiProblems(fields, origins).ranges).toEqual({ "0:0": { code: "overlapsAnother" } });
  });

  it.each([["regular"], ["regular[2]"], ["regular[9]"], ["name"]])(
    "says %s, which names no draft range, as the form's",
    (field) => {
      expect(apiProblems([{ field, code: "overlap" }], origins)).toEqual({
        ranges: {},
        isOtherwise: true,
      });
    },
  );
});
