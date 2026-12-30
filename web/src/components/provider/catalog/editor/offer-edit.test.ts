import { describe, expect, it } from "vitest";
import type { AttributeDefinition } from "@/lib/offer-category";
import { aService, anOffer } from "../catalog-fixtures";
import { aCategory, aServiceCategory, fabric, sweep } from "./editor-fixtures";
import {
  baseOf,
  changedGroupsOf,
  drawsBrand,
  goneCategoryOf,
  isTouched,
  patchBodyOf,
} from "./offer-edit";

// ST-053 slice e3a (design §43.11 items 4 to 6 and 13; D-E3-1, D-E3-2, D-E3-4, D-E3-7, S-108):
// the offer read as a draft, the groups changed, the PATCH body and the rebase.

const fan = (overrides: Parameters<typeof anOffer>[0] = {}) =>
  anOffer({ attributes: { fabric: "COTTON_SILK", sweep: 1200 }, ...overrides });

const definition = (overrides: Partial<AttributeDefinition>): AttributeDefinition => ({
  ...sweep,
  ...overrides,
});

describe("the offer read as a draft (draftOf)", () => {
  it("copies every value as the form types it", () => {
    const { held, shown, cleared, dropped, isDetailsForced } = baseOf(
      fan({
        titleKn: "ಫ್ಯಾನ್",
        description: "Quiet",
        price: { ...anOffer().price, type: "FIXED", amount: 2499.5, mrp: 2999 },
        stock: { status: "LOW_STOCK", quantity: 3, confirmedAt: null, freshness: "UNKNOWN" },
        validUntil: "2027-01-31T18:29:59Z",
      }),
      aCategory(),
    );
    expect(held).toMatchObject({
      kind: null,
      name: "Ceiling fan",
      nameKn: "ಫ್ಯಾನ್",
      brand: "Breeze",
      description: "Quiet",
      descriptionKn: "",
      sku: "FAN-1200",
      validUntil: "2027-01-31",
      priceType: "FIXED",
      amount: "2499.5",
      maxAmount: "",
      mrp: "2999",
      stockStatus: "LOW_STOCK",
      stockQuantity: "3",
    });
    expect([...held.attributes]).toEqual([
      ["fabric", "COTTON_SILK"],
      ["sweep", "1200"],
    ]);
    expect(shown).toEqual(held);
    expect(cleared).toEqual([]);
    expect(dropped).toBe(0);
    expect(isDetailsForced).toBe(false);
  });

  it("reads an unknown stock and no end date as empty, and a service's batches in order", () => {
    const { held } = baseOf(
      aService({
        batches: [
          {
            days: ["MON"],
            startTime: "09:00",
            endTime: "10:00",
            ageGroup: null,
            level: "BEGINNER",
            note: null,
          },
          {
            days: ["SAT"],
            startTime: "07:00",
            endTime: "08:00",
            ageGroup: "ADULTS",
            level: null,
            note: "Mats",
          },
        ],
      }),
      aServiceCategory(),
    );
    expect(held.stockStatus).toBe("");
    expect(held.validUntil).toBe("");
    expect(held.batches.map((batch) => [batch.level, batch.ageGroup, batch.note])).toEqual([
      ["BEGINNER", "", ""],
      ["", "ADULTS", "Mats"],
    ]);
    expect(
      baseOf(fan({ stock: { ...anOffer().stock!, status: "UNKNOWN" } }), aCategory()).held
        .stockStatus,
    ).toBe("");
  });

  it("keeps a MIXED category's kind, the offer's", () => {
    expect(baseOf(aService(), aServiceCategory({ kind: "MIXED" })).held.kind).toBe("SERVICE");
  });

  it("S-108: reads only a definition's own value: `constructor`, `__proto__` empty", () => {
    const category = aCategory({
      attributes: [
        definition({ key: "constructor", kind: "TEXT" }),
        definition({ key: "__proto__", kind: "TEXT" }),
      ],
    });
    const { held, dropped } = baseOf(anOffer({ attributes: {} }), category);
    expect([...held.attributes]).toEqual([]);
    expect(dropped).toBe(0);
  });

  it("counts keys no definition names, a `__proto__` too, and never draws them", () => {
    const attributes = JSON.parse('{"fabric":"LINEN","__proto__":"x","old":1}') as Record<
      string,
      unknown
    >;
    const base = baseOf(anOffer({ attributes }), aCategory());
    expect(base.dropped).toBe(2);
    expect([...base.held.attributes]).toEqual([["fabric", "LINEN"]]);
    expect(base.isDetailsForced).toBe(true);
  });

  it("copies a value by its definition's kind; another shape is counted as dropped", () => {
    const category = aCategory({
      attributes: [
        definition({ key: "size", kind: "NUMBER" }),
        definition({ key: "infinite", kind: "NUMBER" }),
        definition({ key: "smart", kind: "BOOLEAN" }),
        definition({ key: "notBool", kind: "BOOLEAN" }),
        definition({ key: "colour", kind: "ENUM", choices: [{ value: "RED", label: null }] }),
        definition({ key: "otherColour", kind: "ENUM", choices: [{ value: "RED", label: null }] }),
        definition({ key: "note", kind: "TEXT" }),
        definition({ key: "notText", kind: "TEXT" }),
        definition({ key: "absent", kind: "TEXT" }),
        definition({ key: "blank", kind: "TEXT" }),
        { ...fabric, key: "badIdentity" },
      ],
    });
    const { held, dropped } = baseOf(
      anOffer({
        attributes: {
          size: 4,
          infinite: "4",
          smart: false,
          notBool: "yes",
          colour: "RED",
          otherColour: "BLUE",
          note: "Hand made",
          notText: 3,
          blank: null,
          badIdentity: "WOOL",
        },
      }),
      category,
    );
    expect(Object.fromEntries(held.attributes)).toEqual({
      size: "4",
      smart: "false",
      colour: "RED",
      note: "Hand made",
    });
    // infinite, notBool, otherColour, notText: details; an identity value isn't the details'.
    expect(dropped).toBe(4);
  });

  it("D-E3-1: clears what the category no longer takes, and says so", () => {
    const category = aCategory({
      rules: { ...aCategory().rules, allowedPriceTypes: ["QUOTE"], isStockTracked: false },
    });
    const base = baseOf(fan(), category);
    expect(base.cleared).toEqual(["priceType", "stock"]);
    expect(base.shown).toMatchObject({ priceType: null, stockStatus: "", stockQuantity: "" });
    expect(base.held).toMatchObject({ priceType: "FIXED", stockStatus: "IN_STOCK" });
    const service = baseOf(
      aService({
        batches: [
          {
            days: ["MON"],
            startTime: "09:00",
            endTime: "10:00",
            ageGroup: null,
            level: null,
            note: null,
          },
        ],
      }),
      aServiceCategory({ rules: { ...aServiceCategory().rules, areBatchesAllowed: false } }),
    );
    expect(service.cleared).toEqual(["batches"]);
  });

  it("D-E3-1: a required detail that is empty forces the details to be sent", () => {
    const category = aCategory({ attributes: [fabric, { ...sweep, isRequired: true }] });
    expect(baseOf(fan({ attributes: { fabric: "LINEN" } }), category).isDetailsForced).toBe(true);
    // A required identity detail isn't the details' to send.
    expect(baseOf(fan({ attributes: { sweep: 1 } }), category).isDetailsForced).toBe(false);
  });

  it("D-E8: a category that is gone takes nothing and no details", () => {
    const gone = goneCategoryOf("category-1");
    expect(gone).toMatchObject({ id: "category-1", attributes: [], kind: "MIXED" });
    expect(gone.rules.isRestricted).toBe(true);
  });
});

describe("drawsBrand (DEC-112)", () => {
  const none = { brand: null, model: null };
  const service = (saved: Parameters<typeof aService>[0]) =>
    baseOf(aService(saved), aServiceCategory());

  it("draws a product's always, and a service's only where one was saved", () => {
    const product = baseOf(fan(none), aCategory());
    expect(drawsBrand(product, product.shown)).toBe(true);
    const bare = service(none);
    expect(drawsBrand(bare, bare.shown)).toBe(false);
    for (const saved of [{ brand: "Prana" }, { model: "Mat 2" }]) {
      const base = service({ ...none, ...saved });
      expect(drawsBrand(base, base.shown), JSON.stringify(saved)).toBe(true);
      // It stays while the owner takes it off, and until that is saved.
      expect(drawsBrand(base, { ...base.shown, brand: "", model: "" })).toBe(true);
    }
  });

  it("keeps one that was typed while someone else took the saved one off", () => {
    const bare = service(none);
    expect(drawsBrand(bare, { ...bare.shown, brand: "Prana" })).toBe(true);
    expect(drawsBrand(bare, { ...bare.shown, model: "Mat 2" })).toBe(true);
  });
});

describe("the groups changed and their PATCH (D-E3-2, D-E3-4, AC-e9)", () => {
  const base = baseOf(fan(), aCategory());

  it("sends nothing when nothing changed", () => {
    expect(changedGroupsOf(base, base.shown)).toEqual([]);
    expect(isTouched(base, base.shown)).toBe(false);
  });

  it("AC-e9: a description-only change sends the description alone", () => {
    const draft = { ...base.shown, description: " Quiet " };
    const groups = changedGroupsOf(base, draft);
    expect(groups).toEqual(["description"]);
    expect(patchBodyOf(base, draft, groups)).toEqual({ description: "Quiet", descriptionKn: null });
    expect(isTouched(base, draft)).toBe(true);
  });

  it("D-E3-2: the SKU and the end date are separate keys", () => {
    const draft = { ...base.shown, sku: "FAN-2" };
    const groups = changedGroupsOf(base, draft);
    expect(patchBodyOf(base, draft, groups)).toEqual({ sku: "FAN-2" });
    const until = { ...base.shown, validUntil: "2027-03-01" };
    expect(patchBodyOf(base, until, changedGroupsOf(base, until))).toEqual({
      validUntil: "2027-03-01T23:59:59+05:30",
    });
  });

  it("D-E1: the price sends its seven keys, the stock its two", () => {
    const draft = { ...base.shown, amount: "2,599", stockQuantity: "" };
    expect(patchBodyOf(base, draft, changedGroupsOf(base, draft))).toEqual({
      priceType: "FIXED",
      priceAmount: 2599,
      priceMaxAmount: null,
      priceUnit: null,
      priceUnitKn: null,
      priceMinHours: null,
      mrpAmount: null,
      stockStatus: "IN_STOCK",
      stockQuantity: null,
    });
  });

  it("D-E3-4: a name only in the language that changed, and an empty Kannada name as null", () => {
    const withKn = baseOf(fan({ titleKn: "ಫ್ಯಾನ್" }), aCategory());
    const english = { ...withKn.shown, name: "My fan " };
    expect(patchBodyOf(withKn, english, changedGroupsOf(withKn, english))).toEqual({
      titleOverride: "My fan",
    });
    const kannada = { ...withKn.shown, nameKn: " " };
    expect(patchBodyOf(withKn, kannada, changedGroupsOf(withKn, kannada))).toEqual({
      titleOverrideKn: null,
    });
  });

  it("D-E3-1: sends what the category no longer takes, cleared, before anything is typed", () => {
    const untracked = aCategory({ rules: { ...aCategory().rules, isStockTracked: false } });
    const cleared = baseOf(fan(), untracked);
    expect(changedGroupsOf(cleared, cleared.shown)).toEqual(["stock"]);
    expect(patchBodyOf(cleared, cleared.shown, ["stock"])).toEqual({
      stockStatus: null,
      stockQuantity: null,
    });
    expect(isTouched(cleared, cleared.shown)).toBe(false);
    const dropped = baseOf(anOffer({ attributes: { fabric: "LINEN", old: 1 } }), aCategory());
    const body = patchBodyOf(dropped, dropped.shown, changedGroupsOf(dropped, dropped.shown));
    expect(Object.entries(body.attributes as object)).toEqual([]);
    expect(Object.getPrototypeOf(body.attributes)).toBeNull();
    const service = aServiceCategory({
      rules: { ...aServiceCategory().rules, areBatchesAllowed: false },
    });
    const batches = baseOf(
      aService({
        batches: [
          {
            days: ["MON"],
            startTime: "09:00",
            endTime: "10:00",
            ageGroup: null,
            level: null,
            note: null,
          },
        ],
      }),
      service,
    );
    expect(patchBodyOf(batches, batches.shown, changedGroupsOf(batches, batches.shown))).toEqual({
      batches: [],
    });
  });

  it("sends the details without identity keys, the batches whole, and freezes the body", () => {
    const draft = {
      ...base.shown,
      attributes: new Map([
        ["fabric", "LINEN"],
        ["sweep", "900"],
      ]),
    };
    const body = patchBodyOf(base, draft, changedGroupsOf(base, draft));
    expect({ ...(body.attributes as object) }).toEqual({ sweep: 900 });
    // e3b (D-E3-3): the identity goes as `newItem`, its identity keys only, with the names shown.
    expect(JSON.parse(JSON.stringify(body))).toMatchObject({
      newItem: { brand: "Breeze", model: "Hill 1200", attributes: { fabric: "LINEN" } },
      titleOverride: base.shown.name,
      titleOverrideKn: null,
    });
    expect(Object.isFrozen(body)).toBe(true);
    const service = baseOf(aService(), aServiceCategory());
    const typed = {
      ...service.shown,
      batches: [
        { days: ["TUE"], startTime: "18:00", endTime: "19:00", ageGroup: "", level: "", note: "" },
      ],
    };
    expect(patchBodyOf(service, typed, changedGroupsOf(service, typed))).toEqual({
      batches: [
        {
          days: ["TUE"],
          startTime: "18:00",
          endTime: "19:00",
          ageGroup: null,
          level: null,
          note: null,
        },
      ],
    });
  });
});
