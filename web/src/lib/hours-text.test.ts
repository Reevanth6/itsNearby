import { describe, expect, it } from "vitest";
import {
  clockText,
  dayName,
  decidingRows,
  intervalText,
  isAllDay,
  momentDay,
  momentTime,
  specialDatesText,
  weekOf,
} from "./hours-text";

// ST-042 (UX review §13, UX-I18N-07): hours in 12-hour time, day names from Intl, in Asia/Kolkata.
const opening = (dayOfWeek: number, opensAt: string, closesAt: string) => ({
  scheduleKind: "OPENING",
  dayOfWeek,
  opensAt,
  closesAt,
});

describe("hours text", () => {
  it("names ISO days in English and Kannada", () => {
    expect(dayName("en", 1)).toBe("Monday");
    expect(dayName("en", 7)).toBe("Sunday");
    expect(dayName("kn", 1)).toBe("ಸೋಮವಾರ");
  });

  it("writes 12-hour times, 24:00 as midnight", () => {
    expect(clockText("en", "09:00")).toBe("9:00 am");
    expect(clockText("en", "18:30")).toBe("6:30 pm");
    expect(clockText("en", "24:00")).toBe("12:00 am");
    expect(intervalText("en", "09:00", "18:00")).toBe("9:00 am – 6:00 pm");
  });

  it("reads a moment in Bengaluru, not in UTC", () => {
    const moment = new Date("2026-12-14T19:30:00Z"); // Tuesday 01:00 in Bengaluru

    expect(momentTime("en", moment)).toBe("1:00 am");
    expect(momentDay("en", moment)).toBe("Tuesday");
  });

  it("knows a whole day", () => {
    expect(isAllDay("00:00", "24:00")).toBe(true);
    expect(isAllDay("00:00", "23:59")).toBe(false);
    expect(isAllDay("09:00", "24:00")).toBe(false);
  });

  it("decides by opening rows, else service rows, never emergency rows", () => {
    const service = { ...opening(1, "08:00", "20:00"), scheduleKind: "SERVICE" };
    const emergency = { ...opening(1, "00:00", "24:00"), scheduleKind: "EMERGENCY" };

    expect(decidingRows([service, opening(1, "09:00", "18:00"), emergency])).toEqual([
      opening(1, "09:00", "18:00"),
    ]);
    expect(decidingRows([service, emergency])).toEqual([service]);
    expect(decidingRows([emergency])).toEqual([]);
  });

  it("lays out the week Monday first, intervals in order, closed days empty", () => {
    const week = weekOf(
      "en",
      [opening(1, "16:00", "20:00"), opening(1, "09:00", "13:00"), opening(3, "00:00", "24:00")],
      "Open 24 hours",
    );

    expect(week.map((day) => day.name)).toEqual([
      "Monday",
      "Tuesday",
      "Wednesday",
      "Thursday",
      "Friday",
      "Saturday",
      "Sunday",
    ]);
    expect(week[0].intervals).toEqual(["9:00 am – 1:00 pm", "4:00 pm – 8:00 pm"]);
    expect(week[1].intervals).toEqual([]);
    expect(week[2].intervals).toEqual(["Open 24 hours"]);
  });

  it("writes a special row's dates", () => {
    expect(specialDatesText("en", { dateFrom: "2026-12-25", dateTo: "2026-12-25" })).toBe("25 Dec");
    expect(specialDatesText("en", { dateFrom: "2026-12-31", dateTo: "2027-01-02" })).toBe(
      "31 Dec – 2 Jan",
    );
  });
});
