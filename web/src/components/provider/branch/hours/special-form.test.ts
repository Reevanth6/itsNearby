import { describe, expect, it } from "vitest";
import {
  daysAfter,
  emptySpecial,
  hasStarted,
  specialProblems,
  specialRowOf,
  todayInIndia,
  type SpecialValues,
} from "./special-form";

// ST-053 slice d (design §36.3; AC-d6, AC-d7; UX N4, N10; architect D-A2; security S-72): the
// holiday form's checks, which mirror the API's SpecialHoursRules.

const TODAY = "2026-12-21";
const valid: SpecialValues = {
  dateFrom: TODAY,
  dateTo: "2026-12-25",
  kind: "SPECIAL_HOURS",
  opensAt: "10:00",
  closesAt: "14:00",
  note: "Festival hours",
};
const problemsOf = (changes: Partial<SpecialValues>) =>
  specialProblems({ ...valid, ...changes }, TODAY);

describe("todayInIndia", () => {
  it("is Bengaluru's date, which turns at 18:30 UTC", () => {
    expect(todayInIndia(new Date("2026-12-21T18:29:59Z"))).toBe("2026-12-21");
    expect(todayInIndia(new Date("2026-12-21T18:30:00Z"))).toBe("2026-12-22");
  });
});

describe("daysAfter", () => {
  it("counts days across a month and a year", () => {
    expect(daysAfter("2026-12-21", 365)).toBe("2027-12-21");
    expect(daysAfter("2027-02-28", 1)).toBe("2027-03-01");
  });
});

describe("emptySpecial", () => {
  it("starts blank with the kind given", () => {
    expect(emptySpecial("CLOSED")).toEqual({
      dateFrom: "",
      dateTo: "",
      kind: "CLOSED",
      opensAt: "",
      closesAt: "",
      note: "",
    });
  });
});

describe("specialProblems (AC-d6)", () => {
  it("finds none in a valid row", () => {
    expect(problemsOf({})).toEqual({});
  });

  it("asks for both dates", () => {
    expect(problemsOf({ dateFrom: "", dateTo: "21-12-2026" })).toEqual({
      dateFrom: "wp.special.error.date",
      dateTo: "wp.special.error.date",
    });
  });

  it("refuses a start before today", () => {
    expect(problemsOf({ dateFrom: "2026-12-20" })).toEqual({ dateFrom: "wp.special.error.past" });
  });

  it("takes an end 365 days ahead, and refuses one a day later", () => {
    expect(problemsOf({ dateTo: "2027-12-21" })).toEqual({});
    expect(problemsOf({ dateTo: "2027-12-22" })).toEqual({ dateTo: "wp.special.error.far" });
  });

  it("refuses an end before the start, but says nothing of order when the start is wrong", () => {
    expect(problemsOf({ dateFrom: "2026-12-24", dateTo: "2026-12-23" })).toEqual({
      dateTo: "wp.special.error.order",
    });
    expect(problemsOf({ dateFrom: "2026-12-01", dateTo: "2026-12-21" })).toEqual({
      dateFrom: "wp.special.error.past",
    });
    expect(problemsOf({ dateFrom: "2026-12-20", dateTo: "2026-12-19" })).toEqual({
      dateFrom: "wp.special.error.past",
    });
    expect(problemsOf({ dateTo: TODAY })).toEqual({});
  });

  it("asks for times unless the kind is a closure, and refuses the same two", () => {
    expect(problemsOf({ opensAt: "", closesAt: "24:00" })).toEqual({
      opensAt: "wp.special.error.time",
      closesAt: "wp.special.error.time",
    });
    expect(problemsOf({ closesAt: "10:00" })).toEqual({ closesAt: "wp.special.error.sameTime" });
    expect(problemsOf({ kind: "CLOSED", opensAt: "", closesAt: "" })).toEqual({});
  });

  it("keeps the note to one line of at most 200 characters, counted after trimming (N4)", () => {
    expect(problemsOf({ note: "Closed\nfor Diwali" })).toEqual({
      note: "wp.special.error.noteLine",
    });
    expect(problemsOf({ note: "a\u007f" })).toEqual({ note: "wp.special.error.noteLine" });
    // S-74: the C1 controls too, which the API refuses (NEL here, an invisible break).
    expect(problemsOf({ note: "a\u0085b" })).toEqual({ note: "wp.special.error.noteLine" });
    expect(problemsOf({ note: "a\u009f" })).toEqual({ note: "wp.special.error.noteLine" });
    expect(problemsOf({ note: "a b" })).toEqual({});
    expect(problemsOf({ note: ` ${"a".repeat(200)} ` })).toEqual({});
    expect(problemsOf({ note: "a".repeat(201) })).toEqual({ note: "wp.special.error.noteLong" });
  });
});

describe("specialRowOf", () => {
  it("sends a closure without times, and a blank note as none", () => {
    expect(specialRowOf({ ...valid, kind: "CLOSED", note: "  " })).toEqual({
      dateFrom: TODAY,
      dateTo: "2026-12-25",
      kind: "CLOSED",
      opensAt: null,
      closesAt: null,
      note: null,
    });
  });

  it("sends other kinds' times and the trimmed note", () => {
    expect(specialRowOf({ ...valid, note: " Festival hours " })).toEqual({
      dateFrom: TODAY,
      dateTo: "2026-12-25",
      kind: "SPECIAL_HOURS",
      opensAt: "10:00",
      closesAt: "14:00",
      note: "Festival hours",
    });
  });
});

describe("hasStarted (D-A2, S-72)", () => {
  it("is a row that began before today; today's can still be deleted", () => {
    const row = { id: "s1", ...specialRowOf(valid) };
    expect(hasStarted({ ...row, dateFrom: "2026-12-20" }, TODAY)).toBe(true);
    expect(hasStarted(row, TODAY)).toBe(false);
  });
});
