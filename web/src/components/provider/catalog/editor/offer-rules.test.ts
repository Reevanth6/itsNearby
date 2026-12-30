import { describe, expect, it } from "vitest";
import {
  aCategory,
  aDraft,
  aPgCategory,
  aRentalCategory,
  aServiceCategory,
  sweep,
} from "./editor-fixtures";
import { isoDayOf } from "./offer-batches";
import {
  closedReasonOf,
  EMPTY_BATCH,
  EMPTY_DRAFT,
  kindOf,
  priceFieldsOf,
  priceTypesFor,
  withCategory,
} from "./offer-draft";
import { plainDigits, readAmount, readAttributeNumber, readWhole } from "./offer-numbers";
import { apiLength, hasHiddenCharacter, isSku, isUnitText, textCodeOf } from "./offer-texts";

// Built from code points, so this file holds no invisible character (lessons: the editors write
// a `\u` escape as the character itself).
const at = (...codes: number[]) => String.fromCodePoint(...codes);

describe("the price table (AC-e1, D-E2: equal to OfferRules)", () => {
  const rules = aCategory().rules;

  it("offers HOURLY to services only", () => {
    expect(priceTypesFor(rules, "PRODUCT")).toEqual(["FIXED", "STARTING_AT", "QUOTE"]);
    expect(priceTypesFor(rules, "SERVICE")).toEqual(["FIXED", "STARTING_AT", "HOURLY", "QUOTE"]);
  });

  it.each([
    [
      "QUOTE",
      "PRODUCT",
      { amount: false, maxAmount: false, unit: false, minHours: false, mrp: false },
    ],
    [
      "FIXED",
      "PRODUCT",
      { amount: true, maxAmount: false, unit: true, minHours: false, mrp: true },
    ],
    [
      "STARTING_AT",
      "PRODUCT",
      { amount: true, maxAmount: true, unit: true, minHours: false, mrp: true },
    ],
    [
      "STARTING_AT",
      "SERVICE",
      { amount: true, maxAmount: true, unit: true, minHours: false, mrp: false },
    ],
    [
      "HOURLY",
      "SERVICE",
      { amount: true, maxAmount: false, unit: false, minHours: true, mrp: false },
    ],
  ] as const)("gives %s for a %s its fields", (type, kind, fields) => {
    expect(priceFieldsOf(type, kind)).toEqual(fields);
  });

  it("gives no type no fields", () => {
    expect(Object.values(priceFieldsOf(null, "PRODUCT")).some(Boolean)).toBe(false);
  });
});

describe("kindOf and closedReasonOf (§41.3 item 4)", () => {
  it("takes the category's kind, or a MIXED category's choice", () => {
    expect(kindOf(aCategory(), aDraft({ kind: "SERVICE" }))).toBe("PRODUCT");
    expect(kindOf(aCategory({ kind: "MIXED" }), aDraft({ kind: "SERVICE" }))).toBe("SERVICE");
    expect(kindOf(aCategory({ kind: "MIXED" }), EMPTY_DRAFT)).toBeNull();
  });

  it.each([
    ["directory-only", { isDirectoryOnly: true }, "PRODUCT", "directoryOnly"],
    ["restricted", { isRestricted: true }, "PRODUCT", "restricted"],
    ["without prices for products", { allowedPriceTypes: ["HOURLY"] }, "PRODUCT", "noPriceProduct"],
    ["without prices for services", { allowedPriceTypes: [] }, "SERVICE", "noPriceService"],
    ["open", {}, "PRODUCT", null],
    ["open, before a MIXED choice", { allowedPriceTypes: [] }, null, null],
  ] as const)("says a %s category's reason", (_, change, kind, reason) => {
    const category = aCategory({ rules: { ...aCategory().rules, ...change } });

    expect(closedReasonOf(category, kind)).toBe(reason);
  });
});

describe("withCategory (D-E2-6, E2-UX2)", () => {
  const yoga = aServiceCategory();
  const batch = { ...EMPTY_BATCH, days: ["MON"], startTime: "06:00", endTime: "07:00" };

  it("keeps names, amounts and descriptions, and clears what the new one doesn't take", () => {
    const draft = aDraft({
      mrp: "2,999",
      description: "Quiet",
      attributes: new Map([["fabric", "LINEN"]]),
    });

    const change = withCategory(draft, "PRODUCT", yoga, undefined);

    expect(change.cleared).toEqual(["mrp", "stock", "details"]);
    expect(change.draft).toMatchObject({
      name: "Usha ceiling fan",
      amount: "2,499",
      description: "Quiet",
    });
    expect(change.draft).toMatchObject({ mrp: "", stockStatus: "", stockQuantity: "" });
    expect(change.draft.attributes.size).toBe(0);
  });

  it("clears a price type the new category doesn't take, and batches a product can't have", () => {
    const fans = aCategory({ rules: { ...aCategory().rules, allowedPriceTypes: ["FIXED"] } });
    const draft = aDraft({ priceType: "HOURLY", stockStatus: "", batches: [batch] });

    const change = withCategory(draft, "SERVICE", fans, undefined);

    expect(change.cleared).toEqual(["priceType", "batches"]);
    expect(change.draft.priceType).toBeNull();
    expect(change.draft.batches).toEqual([]);
  });

  it.each([
    [{ brand: "Usha" }, "a room", aPgCategory()],
    [{ model: "Striker" }, "a room", aPgCategory()],
    [{ brand: "Usha" }, "a service", yoga],
    [{ model: "Striker" }, "a service", yoga],
  ])(
    "clears %j for %s, which has neither, and brings it back (ST-114, DEC-112)",
    (typed, _, next) => {
      const plain = { stockStatus: "", stockQuantity: "", attributes: new Map() };
      const draft = aDraft({ brand: "", model: "", ...plain, ...typed });

      const change = withCategory(draft, "PRODUCT", next, undefined);

      expect(change.cleared).toContain("brand");
      expect(change.draft).toMatchObject({ brand: "", model: "" });
      expect(withCategory(change.draft, "SERVICE", aCategory(), draft).draft).toMatchObject(typed);
      const empty = aDraft({ brand: "", model: "", ...plain });
      expect(withCategory(empty, "PRODUCT", next, undefined).cleared).not.toContain("brand");
    },
  );

  it("says nothing was cleared when nothing was there", () => {
    const draft = aDraft({ stockStatus: "", attributes: new Map([["fabric", ""]]) });

    expect(withCategory(draft, "PRODUCT", yoga, undefined).cleared).toEqual([]);
  });

  it("takes the kind the offer had as a MIXED category's choice", () => {
    const mixed = aCategory({ kind: "MIXED" });

    const change = withCategory(aDraft(), "PRODUCT", mixed, undefined);

    expect(change.draft.kind).toBe("PRODUCT");
    expect(change.draft.stockStatus).toBe("IN_STOCK");
    expect(withCategory(aDraft(), null, mixed, undefined).draft.stockStatus).toBe("");
  });

  it("says a MIXED choice was reset when the new kind differs, never when it is the same", () => {
    const draft = aDraft({ kind: "PRODUCT", stockStatus: "", attributes: new Map() });

    expect(withCategory(draft, "PRODUCT", yoga, undefined).cleared).toEqual(["kind"]);
    expect(withCategory(draft, "PRODUCT", yoga, undefined).draft.kind).toBeNull();
    expect(withCategory(draft, "PRODUCT", aCategory(), undefined).cleared).toEqual([]);
  });

  it("brings back what was cleared when the old category is chosen again", () => {
    const before = aDraft({
      mrp: "2,999",
      stockQuantity: "4",
      attributes: new Map([
        ["fabric", "LINEN"],
        ["sweep", "1200"],
      ]),
    });
    const inYoga = withCategory(before, "PRODUCT", yoga, undefined).draft;

    const back = withCategory({ ...inYoga, name: "Fan" }, "SERVICE", aCategory(), before).draft;

    expect(back).toMatchObject({
      name: "Fan",
      mrp: "2,999",
      stockStatus: "IN_STOCK",
      stockQuantity: "4",
    });
    expect([...back.attributes]).toEqual([
      ["fabric", "LINEN"],
      ["sweep", "1200"],
    ]);
    const untyped = { ...inYoga, priceType: null };
    expect(withCategory(untyped, "SERVICE", aCategory(), before).draft.priceType).toBe("FIXED");
  });

  it("keeps what was typed since over what is remembered", () => {
    const remembered = aDraft({
      kind: "SERVICE",
      priceType: "QUOTE",
      batches: [batch],
      attributes: new Map([["sweep", "900"]]),
    });
    const typed = aDraft({
      kind: null,
      priceType: "FIXED",
      attributes: new Map([
        ["sweep", "1200"],
        ["fabric", ""],
      ]),
    });
    const mixed = aServiceCategory({ kind: "MIXED", attributes: [sweep] });

    const back = withCategory(typed, null, mixed, remembered).draft;

    expect(back).toMatchObject({ kind: "SERVICE", priceType: "FIXED", batches: [batch] });
    expect(back.attributes.get("sweep")).toBe("1200");
    const kept = withCategory(aDraft({ batches: [batch] }), null, mixed, remembered).draft;
    expect(kept.batches).toEqual([batch]);
  });
});

describe("numbers as typed (E-UX13, D-E19, D-E2-3)", () => {
  it("reads lakh grouping, spaces and Kannada digits", () => {
    expect(plainDigits(`1,49,999 .${at(0x0ce5 + 1, 0x0cef)}`)).toBe("149999.09");
    expect(readAmount("1,49,999.5")).toEqual({
      status: "read",
      value: 149999.5,
      text: "149999.50",
    });
    expect(readAmount(at(0x0ce8, 0x0ce6, 0x0ce6))).toEqual({
      status: "read",
      value: 200,
      text: "200.00",
    });
  });

  it.each([
    ["", "empty"],
    ["12.345", "invalid"],
    ["12.", "invalid"],
    ["1e3", "invalid"],
    ["-5", "invalid"],
    ["0", "out-of-range"],
    ["0.00", "out-of-range"],
    ["1,00,00,000.01", "out-of-range"],
  ])("reads the amount %j as %s", (typed, status) => {
    expect(readAmount(typed).status).toBe(status);
  });

  it("takes 1 crore, the ceiling, and leading zeros", () => {
    expect(readAmount("1,00,00,000")).toMatchObject({ status: "read", text: "10000000.00" });
    expect(readAmount("007.5")).toMatchObject({ text: "7.50" });
  });

  it.each([
    ["", 0, 9, { status: "empty" }],
    ["1.5", 0, 9, { status: "invalid" }],
    ["10", 0, 9, { status: "out-of-range" }],
    ["0", 1, 9, { status: "out-of-range" }],
    ["0", 0, 9, { status: "read", value: 0, text: "0" }],
    ["0009", 0, 9, { status: "read", value: 9, text: "9" }],
  ])("reads the whole number %j in %i–%i", (typed, minimum, maximum, read) => {
    expect(readWhole(typed, minimum, maximum)).toEqual(read);
  });

  it.each([
    ["-12.5", { status: "read", value: -12.5, text: "-12.50" }],
    ["0", { status: "read", value: 0, text: "0.00" }],
    ["9876543210", { status: "out-of-range" }],
    ["-1,00,00,001", { status: "out-of-range" }],
    ["1.234", { status: "invalid" }],
    ["-", { status: "invalid" }],
    [" ", { status: "empty" }],
  ])("reads the attribute number %j", (typed, read) => {
    expect(readAttributeNumber(typed)).toEqual(read);
  });
});

describe("texts as the API counts them (D-E2-8, S-76)", () => {
  it("counts NFKC, trimmed, in UTF-16 units", () => {
    expect(apiLength(`  ${at(0xfb01)}  `)).toBe(2);
    expect(apiLength(at(0x1f600))).toBe(2);
  });

  it.each([
    ["a line feed", at(0x0a), false, true],
    ["a line feed in a description", at(0x0a), true, false],
    ["a carriage return in a description", at(0x0d), true, false],
    ["a tab in a description", at(0x09), true, true],
    ["DEL", at(0x7f), false, true],
    ["a C1 control", at(0x9f), false, true],
    ["U+202E", at(0x202e), false, true],
    ["U+2066", at(0x2066), false, true],
    ["U+200F", at(0x200f), false, true],
    ["ZWNJ", at(0x200c), false, false],
    ["ZWJ", at(0x200d), false, false],
    ["U+2070, past the isolates", at(0x2070), false, false],
  ])("finds %s hidden: %s, %s", (_, character, allowsLineBreaks, isHidden) => {
    expect(hasHiddenCharacter(`Fan${character}`, allowsLineBreaks)).toBe(isHidden);
  });

  it.each([
    ["", { isRequired: true }, "required"],
    ["  ", {}, null],
    ["A", {}, "too_short"],
    ["Ab", {}, null],
    ["Abcd", {}, "too_long"],
    [`A${at(0x202e)}b`, {}, "invalid"],
  ])("gives %j the code %s", (text, change, code) => {
    expect(textCodeOf(text, { field: "f", minimum: 2, maximum: 3, ...change })).toBe(code);
  });

  it.each([
    ["kg", true],
    ["ಕೆಜಿ", true],
    [`ಕ${at(0x200c)}ಜಿ`, true],
    ["sq. m²", true],
    ["12", false],
    ["1 2", false],
    ["./-", false],
    ["kg!", false],
  ])("reads the unit %j as allowed: %s", (unit, isAllowed) => {
    expect(isUnitText(unit)).toBe(isAllowed);
  });

  it.each([
    ["FAN-1200/b._x", true],
    [" FAN ", true],
    ["FAN 1", false],
    ["ಫ್ಯಾನ್", false],
    ["A".repeat(65), false],
  ])("reads the SKU %j as allowed: %s", (sku, isAllowed) => {
    expect(isSku(sku)).toBe(isAllowed);
  });
});

describe("batch days", () => {
  it("numbers the days from Monday", () => {
    expect(isoDayOf("MON")).toBe(1);
    expect(isoDayOf("SUN")).toBe(7);
  });
});

describe("changing to and from a rental (ST-110)", () => {
  const rentals = aRentalCategory();

  it("clears a range and a unit that is no period, says so, and brings them back", () => {
    const perKilo = { maxAmount: "900", unit: "kg", unitKn: "ಕೆಜಿ" };
    const draft = aDraft({ priceType: "STARTING_AT", ...perKilo });

    const there = withCategory(draft, "PRODUCT", rentals, undefined);
    const back = withCategory(there.draft, "SERVICE", aCategory(), draft);

    expect(there.cleared).toEqual(expect.arrayContaining(["maxAmount", "unit"]));
    expect(there.draft).toMatchObject({
      priceType: "STARTING_AT",
      maxAmount: "",
      unit: "",
      unitKn: "",
    });
    expect(back.draft).toMatchObject(perKilo);
  });

  it("keeps a unit that is a period, and says nothing of an empty one", () => {
    const monthly = withCategory(
      aDraft({ unit: "month", unitKn: "ತಿಂಗಳು" }),
      "SERVICE",
      rentals,
      undefined,
    );
    const bare = withCategory(aDraft({ unit: "" }), "SERVICE", rentals, undefined);

    expect(monthly.draft).toMatchObject({ unit: "month", unitKn: "ತಿಂಗಳು" });
    expect([...monthly.cleared, ...bare.cleared]).not.toContain("unit");
  });

  it("charges a fixed rent until the owner says it is the lowest", () => {
    expect(withCategory(EMPTY_DRAFT, null, rentals, undefined).draft.priceType).toBe("FIXED");
    const hourly = withCategory(aDraft({ priceType: "HOURLY" }), "SERVICE", rentals, undefined);
    expect(hourly.draft.priceType).toBe("FIXED");
    expect(hourly.cleared).toContain("priceType");
  });
});
