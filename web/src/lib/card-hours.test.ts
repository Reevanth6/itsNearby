import { describe, expect, it } from "vitest";
import { cardHoursOf, openStateText } from "./card-hours";

// ST-097b: "Open now · Closes 9:00 pm" on a result, from the API's own state (03 §4.7).

const SPLIT_DAY = [
  { opensAt: "09:00", closesAt: "13:00" },
  { opensAt: "16:00", closesAt: "21:00" },
];
/** A time in Bengaluru on one Thursday. */
const at = (clock: string) => Date.parse(`2026-12-24T${clock}:00+05:30`);
const provider = (fields: object) => cardHoursOf({ resultKind: "PROVIDER", ...fields });

describe("a card's hours", () => {
  it.each([
    ["a potential seller's", { resultKind: "POTENTIAL_SELLER", openNow: true }],
    ["hours not provided", { openNow: null }],
    ["a state of another shape", { openNow: "yes" }],
  ])("say nothing for %s", (_case, fields) => {
    expect(provider(fields)).toBeNull();
  });

  it("leave out an interval of another shape, and keep the state", () => {
    const todayHours = [null, "09:00", { opensAt: "9", closesAt: "21:00" }, SPLIT_DAY[0]];

    expect(provider({ openNow: true, todayHours })).toEqual({
      isOpen: true,
      today: [SPLIT_DAY[0]],
    });
    expect(provider({ openNow: false })).toEqual({ isOpen: false, today: [] });
  });
});

describe("open or closed, and until when", () => {
  it.each([
    ["open", true, "10:30", "Open now · Closes 1:00 pm"],
    ["open from this minute", true, "16:00", "Open now · Closes 9:00 pm"],
    ["closed for lunch", false, "13:00", "Closed now · Opens 4:00 pm"],
    ["closed before the day starts", false, "07:15", "Closed now · Opens 9:00 am"],
    ["closed for the day", false, "21:00", "Closed now"],
    // Last night's hours, which today's don't hold: the API's state stands, without a time.
    ["open since yesterday", true, "02:00", "Open now"],
  ])("%s", (_case, isOpen, clock, text) => {
    expect(openStateText("en", { isOpen, today: SPLIT_DAY }, at(clock))).toBe(text);
  });

  it("names no time for a day that ends at midnight, as the next may go on", () => {
    const today = [{ opensAt: "00:00", closesAt: "24:00" }];

    expect(openStateText("en", { isOpen: true, today }, at("23:59"))).toBe("Open now");
  });
});
