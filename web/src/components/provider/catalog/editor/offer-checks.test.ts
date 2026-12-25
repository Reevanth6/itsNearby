import { describe, expect, it } from "vitest";
import {
  aCategory,
  aDraft,
  aRentalCategory,
  aServiceCategory,
  context,
  fabric,
  FIRST_DAY,
  LAST_DAY,
  sweep,
} from "./editor-fixtures";
import { createBodyOf } from "./offer-body";
import { checkDraft } from "./offer-checks";
import { EMPTY_BATCH, EMPTY_DRAFT } from "./offer-draft";

const at = (...codes: number[]) => String.fromCodePoint(...codes);
const batch = { ...EMPTY_BATCH, days: ["MON", "WED"], startTime: "06:00", endTime: "07:00" };

describe("checkDraft (§41.3 item 11, D-E2-3)", () => {
  it("passes a draft that fills what the category needs", () => {
    expect(checkDraft(aDraft(), context())).toEqual([]);
    const withSweep = new Map([
      ["fabric", "LINEN"],
      ["sweep", "1,200"],
    ]);
    expect(checkDraft(aDraft({ attributes: withSweep }), context())).toEqual([]);
  });

  it("asks a MIXED category's kind before anything else", () => {
    const mixed = aCategory({ kind: "MIXED" });

    expect(checkDraft(aDraft({ name: "" }), context(mixed))).toEqual([
      { field: "newItem.kind", code: "required" },
    ]);
  });

  it("checks the names and descriptions under the API's field names", () => {
    const draft = aDraft({
      name: "F",
      nameKn: "ಫ".repeat(151),
      brand: "B".repeat(61),
      model: `M${at(0x202e)}`,
      description: `Quiet${at(0x0a)}fan`,
      descriptionKn: "ವ".repeat(2001),
    });

    expect(checkDraft(draft, context())).toEqual([
      { field: "newItem.name", code: "too_short" },
      { field: "newItem.nameKn", code: "too_long" },
      { field: "newItem.brand", code: "too_long" },
      { field: "newItem.model", code: "invalid" },
      { field: "descriptionKn", code: "too_long" },
    ]);
    expect(checkDraft(aDraft({ name: " " }), context())).toEqual([
      { field: "newItem.name", code: "required" },
    ]);
  });

  it("needs a price type, and an amount for every type but QUOTE", () => {
    expect(checkDraft(aDraft({ priceType: null }), context())).toEqual([
      { field: "priceType", code: "required" },
    ]);
    expect(checkDraft(aDraft({ amount: "" }), context())).toEqual([
      { field: "priceAmount", code: "required_for_price_type" },
    ]);
    expect(checkDraft(aDraft({ priceType: "QUOTE", amount: "x", mrp: "y" }), context())).toEqual(
      [],
    );
  });

  it("refuses amounts that aren't money, and a range or an MRP below the amount", () => {
    const draft = aDraft({ priceType: "STARTING_AT", amount: "299", maxAmount: "299", mrp: "199" });

    expect(checkDraft(draft, context())).toEqual([
      { field: "priceMaxAmount", code: "range_not_above_amount" },
      { field: "mrpAmount", code: "mrp_below_amount" },
    ]);
    const typed = aDraft({ priceType: "STARTING_AT", amount: "2.999", maxAmount: "0", mrp: "x" });
    expect(checkDraft(typed, context())).toEqual([
      { field: "priceAmount", code: "invalid" },
      { field: "priceMaxAmount", code: "out_of_range" },
      { field: "mrpAmount", code: "invalid" },
    ]);
    expect(
      checkDraft(
        aDraft({ priceType: "STARTING_AT", amount: "299", maxAmount: "999", mrp: "299" }),
        context(),
      ),
    ).toEqual([]);
  });

  it("checks units: their characters, their length, and English beside Kannada", () => {
    expect(checkDraft(aDraft({ unit: "12" }), context())).toEqual([
      { field: "priceUnit", code: "invalid" },
    ]);
    expect(checkDraft(aDraft({ unitKn: "ತಿಂಗಳು" }), context())).toEqual([
      { field: "priceUnit", code: "required" },
    ]);
    expect(checkDraft(aDraft({ unit: "m".repeat(21), unitKn: "ತಿಂಗಳು!" }), context())).toEqual([
      { field: "priceUnit", code: "too_long" },
      { field: "priceUnitKn", code: "invalid" },
    ]);
    expect(checkDraft(aDraft({ unit: "month", unitKn: "ತಿಂಗಳು" }), context())).toEqual([]);
  });

  it("takes HOURLY's minimum hours as a whole number from 1 to 24", () => {
    const yoga = aServiceCategory();
    const hourly = (minHours: string) => aDraft({ priceType: "HOURLY", minHours, stockStatus: "" });

    expect(checkDraft(hourly("2"), context(yoga))).toEqual([]);
    expect(checkDraft(hourly("1.5"), context(yoga))).toEqual([
      { field: "priceMinHours", code: "invalid" },
    ]);
    expect(checkDraft(hourly("25"), context(yoga))).toEqual([
      { field: "priceMinHours", code: "out_of_range" },
    ]);
  });

  it("needs a stock status beside a quantity, and to publish (E2-UX4)", () => {
    const noStatus = aDraft({ stockStatus: "" });

    expect(checkDraft(noStatus, context())).toEqual([]);
    expect(checkDraft(noStatus, context(aCategory(), true))).toEqual([
      { field: "stockStatus", code: "stock_missing" },
    ]);
    expect(checkDraft({ ...noStatus, stockQuantity: "1.5" }, context())).toEqual([
      { field: "stockStatus", code: "required" },
      { field: "stockQuantity", code: "invalid" },
    ]);
    expect(checkDraft(aDraft({ stockQuantity: "1000001" }), context())).toEqual([
      { field: "stockQuantity", code: "out_of_range" },
    ]);
  });

  it("checks no stock where the category doesn't track it", () => {
    const untracked = aCategory({ rules: { ...aCategory().rules, isStockTracked: false } });

    expect(checkDraft(aDraft({ stockStatus: "" }), context(untracked, true))).toEqual([]);
  });

  it("checks each batch: a day, both times, the end after the start, a short note", () => {
    const draft = aDraft({
      stockStatus: "",
      batches: [batch, { ...EMPTY_BATCH, note: "n".repeat(101) }, { ...batch, endTime: "06:00" }],
    });

    expect(checkDraft(draft, context(aServiceCategory()))).toEqual([
      { field: "batches[1].days", code: "required" },
      { field: "batches[1].startTime", code: "required" },
      { field: "batches[1].endTime", code: "required" },
      { field: "batches[1].note", code: "too_long" },
      { field: "batches[2].endTime", code: "invalid" },
    ]);
    const product = aDraft({ batches: [EMPTY_BATCH] });
    expect(checkDraft(product, context())).toEqual([]);
  });

  it("checks attributes under their place: identity on the item, the rest on the offer", () => {
    const text = { ...sweep, key: "note", kind: "TEXT" as const, isRequired: false };
    const flag = { ...sweep, key: "remote", kind: "BOOLEAN" as const, isRequired: true };
    const count = { ...sweep, key: "speeds", kind: "NUMBER" as const };
    const fans = aCategory({ attributes: [fabric, sweep, text, flag, count] });
    const values = new Map([
      ["sweep", "98765432100"],
      ["note", "n".repeat(101)],
    ]);

    expect(checkDraft(aDraft({ attributes: values }), context(fans))).toEqual([
      { field: "newItem.attributes.fabric", code: "required" },
      { field: "attributes.sweep", code: "out_of_range" },
      { field: "attributes.note", code: "too_long" },
      { field: "attributes.remote", code: "required" },
    ]);
    const typed = new Map([
      ["fabric", "LINEN"],
      ["sweep", "12.345"],
      ["remote", "false"],
      ["note", "Silent"],
      ["speeds", "three"],
    ]);
    expect(checkDraft(aDraft({ attributes: typed }), context(fans))).toEqual([
      { field: "attributes.sweep", code: "invalid" },
      { field: "attributes.speeds", code: "invalid" },
    ]);
  });

  it("checks the SKU's characters and the date's bounds (D-E2-8)", () => {
    expect(checkDraft(aDraft({ sku: "FAN 1" }), context())).toEqual([
      { field: "sku", code: "invalid" },
    ]);
    for (const validUntil of [FIRST_DAY, LAST_DAY, ""])
      expect(checkDraft(aDraft({ validUntil }), context())).toEqual([]);
    for (const validUntil of ["2026-12-20", "2027-12-21"])
      expect(checkDraft(aDraft({ validUntil }), context())).toEqual([
        { field: "validUntil", code: "out_of_range" },
      ]);
  });
});

describe("createBodyOf (D-E1, D-E14, D-E2-5, S-94, S-95)", () => {
  it("sends a product's item, its seven price keys, its stock and its attributes", () => {
    const draft = aDraft({
      nameKn: " ಉಷಾ ಫ್ಯಾನ್ ",
      brand: "Usha",
      description: "Quiet",
      sku: " FAN-1 ",
      mrp: "2,999.5",
      unit: "piece",
      stockQuantity: "4",
      validUntil: LAST_DAY,
      attributes: new Map([
        ["fabric", "LINEN"],
        ["sweep", "1,200"],
      ]),
    });

    const body = createBodyOf(draft, aCategory(), "branch-1", true);

    expect(JSON.parse(JSON.stringify(body))).toEqual({
      branchId: "branch-1",
      newItem: {
        categoryId: "category-fans",
        kind: "PRODUCT",
        name: "Usha ceiling fan",
        nameKn: "ಉಷಾ ಫ್ಯಾನ್",
        brand: "Usha",
        model: null,
        attributes: { fabric: "LINEN" },
      },
      description: "Quiet",
      descriptionKn: null,
      sku: "FAN-1",
      priceType: "FIXED",
      priceAmount: 2499,
      priceMaxAmount: null,
      priceUnit: "piece",
      priceUnitKn: null,
      priceMinHours: null,
      mrpAmount: 2999.5,
      attributes: { sweep: 1200 },
      validUntil: "2027-12-20T23:59:59+05:30",
      publish: true,
      stockStatus: "IN_STOCK",
      stockQuantity: 4,
    });
  });

  it("sends a QUOTE's amounts as null whatever was typed, and no stock when there is none", () => {
    const draft = aDraft({
      priceType: "QUOTE",
      mrp: "5",
      unit: "kg",
      stockStatus: "",
      attributes: new Map(),
    });

    const body = createBodyOf(draft, aCategory(), "branch-1", false);

    expect(body).toMatchObject({
      priceType: "QUOTE",
      priceAmount: null,
      priceUnit: null,
      mrpAmount: null,
      stockStatus: null,
      stockQuantity: null,
      validUntil: null,
      publish: false,
    });
    const untracked = aCategory({ rules: { ...aCategory().rules, isStockTracked: false } });
    expect(Object.keys(createBodyOf(draft, untracked, "b", false))).not.toContain("stockStatus");
  });

  it("sends a service's batches and HOURLY's minimum, never an MRP or stock", () => {
    const draft = aDraft({
      priceType: "HOURLY",
      amount: "400",
      minHours: "2",
      mrp: "500",
      batches: [{ ...batch, ageGroup: "ADULTS", level: "BEGINNER", note: " Bring a mat " }, batch],
    });

    const body = createBodyOf(draft, aServiceCategory(), "branch-1", false);

    expect(body).toMatchObject({ priceAmount: 400, priceMinHours: 2, mrpAmount: null });
    expect(body).not.toHaveProperty("stockStatus");
    expect(body.batches).toEqual([
      {
        days: ["MON", "WED"],
        startTime: "06:00",
        endTime: "07:00",
        ageGroup: "ADULTS",
        level: "BEGINNER",
        note: "Bring a mat",
      },
      {
        days: ["MON", "WED"],
        startTime: "06:00",
        endTime: "07:00",
        ageGroup: null,
        level: null,
        note: null,
      },
    ]);
    expect(createBodyOf(draft, aCategory(), "b", false)).not.toHaveProperty("batches");
  });

  it("sends each attribute as its definition's type, and none it doesn't define", () => {
    const flag = { ...sweep, key: "remote", kind: "BOOLEAN" as const };
    const count = { ...sweep, key: "speeds", kind: "NUMBER" as const };
    const text = { ...sweep, key: "note", kind: "TEXT" as const };
    const values = new Map([
      ["remote", "false"],
      ["speeds", "3"],
      ["note", " Silent "],
      ["sweep", ""],
      ["__proto__", "polluted"],
    ]);

    const body = createBodyOf(
      aDraft({ attributes: values }),
      aCategory({ attributes: [flag, count, text, sweep] }),
      "b",
      false,
    );

    expect(JSON.parse(JSON.stringify(body.attributes))).toEqual({
      remote: false,
      speeds: 3,
      note: "Silent",
    });
    expect(Object.getPrototypeOf(body.attributes)).toBeNull();
    expect(({} as Record<string, unknown>).polluted).toBeUndefined();
  });

  it("freezes the body, so a Try again sends the same bytes (S-94)", () => {
    const body = createBodyOf(aDraft(), aCategory(), "b", false);

    expect(Object.isFrozen(body)).toBe(true);
    expect(Object.isFrozen(body.newItem)).toBe(true);
    expect(Object.isFrozen((body.newItem as { attributes: object }).attributes)).toBe(true);
  });
});

describe("a rental's terms (ST-110, equal to RentalRules)", () => {
  const rental = {
    category: aRentalCategory(),
    isPublish: false,
    firstDay: FIRST_DAY,
    lastDay: LAST_DAY,
  };
  const codes = (terms: Record<string, string>, unit = "day") =>
    checkDraft(
      {
        ...EMPTY_DRAFT,
        name: "Activa",
        priceType: "FIXED",
        amount: "400",
        unit,
        attributes: new Map(Object.entries(terms)),
      },
      rental,
    ).map(({ field, code }) => `${field} ${code}`);

  it.each([
    ["nothing said", {}, []],
    ["both halves", { rental_min: "999", rental_min_period: "HOUR" }, []],
    ["no period", { rental_min: "2" }, ["attributes.rental_min_period required"]],
    ["no number", { rental_min_period: "DAY" }, ["attributes.rental_min required"]],
    ["none", { rental_min: "0", rental_min_period: "DAY" }, ["attributes.rental_min out_of_range"]],
    [
      "half a day",
      { rental_min: "0.5", rental_min_period: "DAY" },
      ["attributes.rental_min out_of_range"],
    ],
    [
      "too many",
      { rental_min: "1000", rental_min_period: "DAY" },
      ["attributes.rental_min out_of_range"],
    ],
    [
      "no number at all",
      { rental_min: "two", rental_min_period: "DAY" },
      ["attributes.rental_min invalid"],
    ],
  ])("%s", (_, terms, problems) => {
    expect(codes(terms as Record<string, string>)).toEqual(problems);
  });

  it("needs a period for the rent", () => {
    expect(codes({}, "")).toEqual(["priceUnit required"]);
  });
});
