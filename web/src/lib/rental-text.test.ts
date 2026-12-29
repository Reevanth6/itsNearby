import { describe, expect, it } from "vitest";
import {
  depositText,
  rentalAsksText,
  rentalStateText,
  rentalTimeText,
  rentalTone,
} from "./rental-text";

// ST-112 (RENT-06, DEC-088): a rental's words, the same on its page, a card and its shop's list.

const NOW = Date.parse("2026-12-21T04:30:00Z");
const availability = {
  state: "NOT_CONFIRMED" as const,
  availableFrom: null,
  confirmedAt: null,
  currentUntil: null,
};

describe("depositText (BUG-059)", () => {
  it.each([
    ["10000", "₹10,000"],
    ["150000", "₹1,50,000"],
    ["10,000", "₹10,000"],
    [" ₹ 2000 ", "₹2,000"],
    ["₹2,000, returned the same day", "₹2,000, returned the same day"],
    ["One month's rent", "One month's rent"],
    ["2 months", "2 months"],
    ["1,50,000", "₹1,50,000"],
    ["150,000", "₹1,50,000"],
    ["1,0,0,0", "1,0,0,0"],
    ["10,00,0", "10,00,0"],
  ])("%s reads %s", (typed, text) => expect(depositText(typed)).toBe(text));

  it.each([
    ["1,00,00,00,000", "₹1,00,00,00,000"],
    ["1,000,000,000", "₹1,00,00,00,000"],
    ["1,00,00,00,00,000", "1,00,00,00,00,000"],
    ["1,000,000,000,000", "1,000,000,000,000"],
    ["1,000,000,000,000,000,000,000", "1,000,000,000,000,000,000,000"],
  ])("too long to be a deposit, %s reads %s (BUG-074)", (typed, text) =>
    expect(depositText(typed)).toBe(text),
  );
});

describe("rentalTimeText", () => {
  it("counts hours, days, weeks and months in the reader's language", () => {
    expect(rentalTimeText("en", 1, "DAY")).toBe("1 day");
    expect(rentalTimeText("en", 999, "HOUR")).toBe("999 hours");
    expect(rentalTimeText("en", 2, "month")).toBe("2 months");
    expect(rentalTimeText("kn", 2, "WEEK")).toMatch(/ವಾರ/);
  });

  it.each([
    [0, "DAY"],
    [1.5, "DAY"],
    [1000, "DAY"],
    [Number.NaN, "DAY"],
    [2, "NIGHT"],
    [2, ""],
  ])("says nothing for %s %s", (count, period) => {
    expect(rentalTimeText("en", count, period)).toBeNull();
  });
});

describe("rentalAsksText", () => {
  const asks = (
    count: number | null,
    ...papers: ("DRIVING_LICENCE" | "ID_PROOF" | "ADDRESS_PROOF")[]
  ) =>
    rentalAsksText("en", {
      availability,
      shortest: count === null ? null : { count, period: "DAY" },
      papers,
      stay: null,
    });

  it("says the shortest rental and the papers, whichever there are", () => {
    expect(asks(1, "DRIVING_LICENCE", "ID_PROOF")).toBe(
      "At least 1 day · Bring a driving licence and ID proof",
    );
    expect(asks(null, "DRIVING_LICENCE", "ID_PROOF", "ADDRESS_PROOF")).toBe(
      "Bring a driving licence, ID proof and address proof",
    );
    expect(asks(2)).toBe("At least 2 days");
  });

  it("joins the papers as Kannada does", () => {
    const papers = ["DRIVING_LICENCE", "ID_PROOF"] as const;
    expect(
      rentalAsksText("kn", { availability, shortest: null, papers: [...papers], stay: null }),
    ).toBe("ತನ್ನಿ: ಚಾಲನಾ ಪರವಾನಗಿ ಮತ್ತು ಗುರುತಿನ ಪುರಾವೆ");
  });

  it("says nothing when its shop asks for nothing, or for what it can't read", () => {
    expect(asks(null)).toBeNull();
    expect(asks(0)).toBeNull();
  });
});

describe("a state", () => {
  it("has a colour for what can be had, and none for the rest", () => {
    expect(rentalTone("AVAILABLE")).toBe("good");
    expect(rentalTone("FROM_DATE")).toBe("careful");
    for (const state of ["UNAVAILABLE", "DUE_BACK", "NOT_CONFIRMED"] as const)
      expect(rentalTone(state)).toBe("plain");
  });

  it("names its day", () => {
    const back = { ...availability, state: "FROM_DATE" as const, availableFrom: "2026-12-28" };
    expect(rentalStateText("en", back, NOW)).toBe("Available from 28 Dec");
    expect(rentalStateText("en", availability, NOW)).toBe("Availability not recently confirmed");
  });
});
