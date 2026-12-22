import { describe, expect, it } from "vitest";
import { aService, anOffer } from "../catalog-fixtures";
import { confirmedPartsOf, editFieldOf, groupOfField } from "./edit-fields";
import { aCategory, aServiceCategory } from "./editor-fixtures";
import { baseOf, rebaseOf, withGroup } from "./offer-edit";

// ST-053 slice e3a (design §43.11 items 7 and 13; D-E3, E3-UX4, S-106): the rebase on a newer
// version, and which group a field is in and what a save confirms. CS-10 split these from
// offer-edit.test.ts.

const fan = (overrides: Parameters<typeof anOffer>[0] = {}) =>
  anOffer({ attributes: { fabric: "COTTON_SILK", sweep: 1200 }, ...overrides });

describe("the rebase on a newer version (D-E3, E3-UX4, S-106)", () => {
  const before = baseOf(fan(), aCategory());

  it("takes the saved values of untouched groups, and names those that moved", () => {
    const next = baseOf(
      fan({ price: { ...anOffer().price, amount: 2599 }, version: 6 }),
      aCategory(),
    );
    const { draft, flags } = rebaseOf(before, before.shown, next);
    expect(draft.amount).toBe("2599");
    expect([...flags]).toEqual([["price", "updated"]]);
  });

  it("keeps what was typed: flagged when the saved value moved, landed when it's mine", () => {
    const typed = { ...before.shown, amount: "2,999", description: "Quiet", sku: "FAN-9" };
    const next = baseOf(
      fan({ price: { ...anOffer().price, amount: 2599 }, description: "Quiet", version: 6 }),
      aCategory(),
    );
    const { draft, flags } = rebaseOf(before, typed, next);
    expect(draft).toMatchObject({ amount: "2,999", description: "Quiet", sku: "FAN-9" });
    expect(Object.fromEntries(flags)).toEqual({ price: "kept", description: "landed" });
  });

  it("D-E3-6: a re-read in another category keeps and flags every typed group", () => {
    const typed = { ...before.shown, sku: "FAN-9" };
    const next = baseOf(fan({ categoryId: "category-2" }), aCategory({ id: "category-2" }));
    expect([...rebaseOf(before, typed, next).flags]).toEqual([["sku", "kept"]]);
  });

  it("keeps the identity details the target's when it takes the details from another draft", () => {
    const source = {
      ...before.shown,
      attributes: new Map([
        ["fabric", "LINEN"],
        ["sweep", "900"],
      ]),
    };
    const target = { ...before.shown, attributes: new Map([["fabric", "COTTON_SILK"]]) };
    expect(
      Object.fromEntries(withGroup(target, source, "details", aCategory()).attributes),
    ).toEqual({
      fabric: "COTTON_SILK",
      sweep: "900",
    });
    expect(withGroup(target, { ...source, sku: "X" }, "sku", aCategory()).sku).toBe("X");
    const unsaid = { ...source, attributes: new Map([["fabric", "LINEN"]]) };
    expect(withGroup(target, unsaid, "details", aCategory()).attributes.has("sweep")).toBe(false);
  });

  it("e3b: identity takes the brand, model and identity details, and leaves the rest", () => {
    const source = {
      ...before.shown,
      brand: "Usha",
      model: "",
      sku: "X",
      attributes: new Map([["fabric", "LINEN"]]),
    };
    const target = {
      ...before.shown,
      attributes: new Map([
        ["fabric", "COTTON_SILK"],
        ["sweep", "900"],
      ]),
    };
    const taken = withGroup(target, source, "identity", aCategory());
    expect([taken.brand, taken.model, taken.sku]).toEqual(["Usha", "", target.sku]);
    expect(Object.fromEntries(taken.attributes)).toEqual({ fabric: "LINEN", sweep: "900" });
  });
});

describe("fields, groups and what a save confirms", () => {
  it.each([
    ["priceAmount", "price"],
    ["mrpAmount", "price"],
    ["stockStatus", "stock"],
    ["stockQuantity", "stock"],
    ["newItem.name", "names"],
    ["newItem.nameKn", "names"],
    ["description", "description"],
    ["descriptionKn", "description"],
    ["attributes", "details"],
    ["attributes.sweep", "details"],
    ["batches[0].days", "batches"],
    ["sku", "sku"],
    ["validUntil", "validUntil"],
    ["newItem.brand", "identity"],
    ["newItem.model", "identity"],
    ["newItem.attributes", "identity"],
    ["newItem.attributes.fabric", "identity"],
    ["newItem.kind", null],
  ])("puts %s in %s", (field, group) => {
    expect(groupOfField(field)).toBe(group);
  });

  it("D-E3-4: draws `titleOverride*` at the name inputs", () => {
    expect(editFieldOf("titleOverride")).toBe("newItem.name");
    expect(editFieldOf("titleOverrideKn")).toBe("newItem.nameKn");
    expect(editFieldOf("sku")).toBe("sku");
    // E3-UX6 d: a 409 on the item comes from the identity sent, and is drawn at its first input.
    expect(editFieldOf("catalogItemId")).toBe("newItem.brand");
  });

  it("E-UX7, AC-e9b: a price, stock or a service's details change confirms them", () => {
    const service = aServiceCategory();
    const draft = baseOf(aService(), service).shown;
    expect(confirmedPartsOf(["price", "stock"], aCategory(), draft)).toEqual(["price", "stock"]);
    expect(confirmedPartsOf(["batches"], service, draft)).toEqual(["details"]);
    expect(confirmedPartsOf(["details"], service, draft)).toEqual(["details"]);
    // D-E3-11: a service's identity sends its attributes, which state its details.
    expect(confirmedPartsOf(["identity"], service, draft)).toEqual(["details"]);
    expect(confirmedPartsOf(["identity"], aCategory(), draft)).toEqual([]);
    expect(
      confirmedPartsOf(["description"], aCategory(), baseOf(fan(), aCategory()).shown),
    ).toEqual([]);
    expect(confirmedPartsOf(["sku"], service, draft)).toEqual([]);
  });
});
