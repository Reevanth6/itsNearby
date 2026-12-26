import { describe, expect, it } from "vitest";
import { guestsText, includedText, isStayCategory, isStayFact, sharingText, stayOf } from "./stay";

// ST-114 (DEC-091): a kind of room, checked before it is shown (CS-17), and its words.

describe("a stay", () => {
  it("is read in the page's order, without what it has no words for", () => {
    expect(stayOf({ for: "MEN", included: ["WIFI", "POOL", "FOOD"] })).toEqual({
      guests: "MEN",
      included: ["FOOD", "WIFI"],
    });
    expect(stayOf({ for: "CATS", included: "FOOD" })).toEqual({ guests: null, included: [] });
  });

  it.each([[undefined], [null], ["WOMEN"]])("is none for %j", (value) => {
    expect(stayOf(value)).toBeNull();
  });

  it("says who can stay and what is included", () => {
    const women = { guests: "WOMEN", included: ["FOOD", "WIFI", "ATTACHED_BATHROOM"] } as const;
    const stay = { ...women, included: [...women.included] };
    expect(guestsText("en", stay)).toBe("Women only");
    expect(includedText("en", stay)).toBe("Food, Wi-Fi and attached bathroom");
    expect(includedText("kn", stay)).toMatch(/ಊಟ.*ವೈ-ಫೈ/);
    expect(guestsText("en", { guests: null, included: [] })).toBeNull();
    expect(includedText("en", { guests: null, included: [] })).toBeNull();
  });

  it.each([
    ["SINGLE", "Not shared"],
    ["DOUBLE", "Two people share it"],
    ["TRIPLE", "Three people share it"],
    ["FOUR_OR_MORE", "Four or more people share it"],
    ["DORM", null],
    [undefined, null],
  ])("says how many share a room: %j", (sharing, words) => {
    expect(sharingText("en", sharing)).toBe(words);
  });

  it("is a category's by its own facts", () => {
    expect(isStayCategory({ attributes: [{ key: "stay_food" }] })).toBe(true);
    expect(isStayCategory({ attributes: [{ key: "rental_min_period" }] })).toBe(false);
    expect(["stay_for", "stay_sharing", "stay_ac"].every(isStayFact)).toBe(true);
    expect(isStayFact("rental_min")).toBe(false);
  });
});
