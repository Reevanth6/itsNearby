import { describe, expect, it } from "vitest";
import {
  aCategory,
  aDraft,
  aPgCategory,
  aRentalCategory,
  aServiceCategory,
  context,
} from "./editor-fixtures";
import { createBodyOf } from "./offer-body";
import { checkDraft } from "./offer-checks";
import { kindOf, takesBrand, wordsFor } from "./offer-draft";

// BUG-054, DEC-112: a form speaks of a product, a service, an item for rent or a room, by its
// category and what was chosen in it; a service and a room are asked no brand and model.

describe("what a form is about", () => {
  const mixed = aCategory({ kind: "MIXED" });

  it.each([
    ["a product", aCategory(), null, "general", true],
    ["a service", aServiceCategory(), null, "service", false],
    ["an item for rent", aRentalCategory(), null, "rental", true],
    ["a room", aPgCategory(), null, "stay", false],
    ["a MIXED category's product", mixed, "PRODUCT", "general", true],
    ["a MIXED category's service", mixed, "SERVICE", "service", false],
    ["a MIXED category before the choice", mixed, null, "general", true],
  ] as const)("speaks of %s, and asks its brand or not", (_, category, chosen, words, hasBrand) => {
    const draft = aDraft({ kind: chosen });

    expect(wordsFor(category, draft)).toBe(words);
    expect(takesBrand(category, kindOf(category, draft))).toBe(hasBrand);
  });
});

describe("a brand and a model", () => {
  it("checks a brand only where it is drawn: not for a new service, and on edit (DEC-112)", () => {
    const draft = aDraft({ kind: "SERVICE", brand: "B".repeat(61), stockStatus: "" });
    const chosen = context(aCategory({ kind: "MIXED" }));
    const tooLong = [{ field: "newItem.brand", code: "too_long" }];

    expect(checkDraft(draft, chosen)).toEqual([]);
    expect(checkDraft(draft, { ...chosen, isEdit: true })).toEqual(tooLong);
    expect(checkDraft({ ...draft, kind: "PRODUCT" }, chosen)).toEqual(tooLong);
  });

  it("sends no brand or model with what became a service in a MIXED category (DEC-112)", () => {
    const mixed = aCategory({ kind: "MIXED" });
    const draft = aDraft({ kind: "PRODUCT", brand: "Usha", model: "Bloom" });
    const itemOf = (typed: typeof draft) => createBodyOf(typed, mixed, "branch-1", false).newItem;

    expect(itemOf(draft)).toMatchObject({ kind: "PRODUCT", brand: "Usha", model: "Bloom" });
    expect(itemOf({ ...draft, kind: "SERVICE" })).toMatchObject({
      kind: "SERVICE",
      brand: null,
      model: null,
    });
  });
});
