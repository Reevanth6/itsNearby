import { describe, expect, it } from "vitest";
import type { AttributeDefinition } from "@/lib/offer-category";
import { isolated } from "../catalog-text";
import { aCategory, aRentalCategory } from "./editor-fixtures";
import { inputIdOf, refusalOf, wordsOf } from "./offer-errors";

// ST-053 slice e2 (design §41.9, §41.10; E2-UX5, S-80): every problem the editor or the API names
// reads as what to do, by field where the code alone can't say.

const note: AttributeDefinition = {
  key: "note",
  kind: "TEXT",
  label: "Note",
  unit: null,
  isRequired: false,
  isIdentity: false,
  choices: [],
};
const flag: AttributeDefinition = { ...note, key: "flag", kind: "BOOLEAN", label: "Flag" };
const category = aCategory({ attributes: [...aCategory().attributes, note, flag] });
const english = {
  category,
  words: "general" as const,
  locale: "en" as const,
  lastDayText: "20 Dec 2027",
};
const words = (field: string, code: string) => wordsOf({ field, code }, english);

describe("wordsOf", () => {
  it.each([
    ["newItem.categoryId", "Choose a category."],
    ["newItem.kind", "Choose whether it's a product or a service."],
    ["priceType", "Choose how you charge."],
    ["stockStatus", "Choose the stock."],
    ["priceUnit", "Add the unit in English too."],
    ["batches[0].days", "Choose at least one day."],
    ["batches[2].startTime", "Choose a time."],
    ["batches[2].endTime", "Choose a time."],
    // B12: a choice is chosen, a box filled in.
    ["newItem.attributes.fabric", `Choose ${isolated("Fabric")}.`],
    ["attributes.flag", `Choose ${isolated("Flag")}.`],
    ["attributes.note", `Fill in ${isolated("Note")}.`],
    ["attributes.sweep", `Fill in ${isolated("Sweep")}.`],
    ["newItem.name", "Fill this in."],
    ["attributes.gone", "Fill this in."],
  ])("says what %s needs when it's required", (field, expected) => {
    expect(words(field, "required")).toBe(expected);
  });

  it.each([
    ["priceAmount", "Use digits with up to two decimals, e.g. 1499.50."],
    ["mrpAmount", "Use digits with up to two decimals, e.g. 1499.50."],
    ["priceUnitKn", "Use letters, digits, spaces and . / - only, and not only digits."],
    ["sku", "Use English letters, digits and . _ / - only, with no spaces."],
    ["priceMinHours", "Enter 1 to 24 hours."],
    ["stockQuantity", "Enter 0 to 10,00,000."],
    ["validUntil", "Choose a date from today to 20 Dec 2027."],
    ["batches[1].startTime", "Choose a time."],
    ["batches[1].endTime", "End after the start time, on the same day."],
    [
      "batches[1].note",
      "Remove the hidden or special characters (they often come from copy and paste).",
    ],
    [
      "descriptionKn",
      "Remove the hidden or special characters (they often come from copy and paste).",
    ],
    [
      "attributes.note",
      "Remove the hidden or special characters (they often come from copy and paste).",
    ],
    ["attributes.sweep", "Use a number with up to two decimals."],
    ["attributes.flag", "This doesn't look right. Check it and try again."],
    ["batches[1].days", "This doesn't look right. Check it and try again."],
    ["branchId", "This doesn't look right. Check it and try again."],
  ])("says how %s goes when it's invalid", (field, expected) => {
    expect(words(field, "invalid")).toBe(expected);
  });

  it.each([
    ["newItem.name", "too_short", "Use at least 2 characters."],
    ["newItem.model", "too_long", "Use at most 80 characters."],
    ["batches[0].note", "too_long", "Use at most 100 characters."],
    ["attributes.note", "too_long", "Use at most 100 characters."],
    ["attributes.sweep", "too_long", "This doesn't look right. Check it and try again."],
    ["sku", "too_short", "This doesn't look right. Check it and try again."],
  ])("names %s's length for %s", (field, code, expected) => {
    expect(words(field, code)).toBe(expected);
  });

  it.each([
    ["batches", "too_many", "At most 10 batches."],
    ["attributes", "too_many", "Too many details – at most 30."],
    ["newItem.attributes", "too_many", "Too many details – at most 30."],
    ["priceType", "too_many", "This doesn't look right. Check it and try again."],
    ["priceMaxAmount", "out_of_range", "Enter more than ₹0 and at most ₹1,00,00,000."],
    ["attributes.sweep", "out_of_range", "This number is out of range."],
  ])("says %s's %s", (field, code, expected) => {
    expect(words(field, code)).toBe(expected);
  });

  it.each([
    ["sku", "conflict", "Another product or service at this branch has this SKU."],
    [
      "catalogItemId",
      "conflict",
      "This branch already lists this, with the same name, brand, model and details. " +
        "Change one of them, or find it in your list.",
    ],
    ["branchId", "conflict", "This couldn't be saved. Check it and try again."],
    [
      "status",
      "owner_required",
      "Drafts can be published once your business's ownership is verified.",
    ],
    ["status", "stock_missing", "Choose the stock – it's needed to publish."],
    [
      "attributes.fabric",
      "identity_attribute",
      "Something on this page is out of date. Reload the page and try again.",
    ],
    [
      "newItem",
      "only_one",
      "Something on this page is out of date. Reload the page and try again.",
    ],
    [
      "priceUnit",
      "unit_not_allowed",
      "No unit with this kind of price: per hour is always per hour, and Price on enquiry " +
        "has none.",
    ],
    ["sources[0]", "duplicate", "This couldn't be saved. Check it and try again."],
    ["sources[0]", "same_branch", "This couldn't be saved. Check it and try again."],
    ["priceAmount", "kind", "This couldn't be saved. Check it and try again."],
    ["priceAmount", "constructor", "This couldn't be saved. Check it and try again."],
  ])("says %s's %s", (field, code, expected) => {
    expect(words(field, code)).toBe(expected);
  });

  it("speaks Kannada and repeats no value typed", () => {
    const kannada = { ...english, locale: "kn" as const };
    expect(wordsOf({ field: "newItem.name", code: "too_long" }, kannada)).toBe(
      "ಗರಿಷ್ಠ 150 ಅಕ್ಷರ ಬಳಸಿ.",
    );
  });
});

describe("refusalOf", () => {
  it.each([
    ["price_type_not_allowed", "wp.offer.refused.priceType", "priceType"],
    ["category_directory_only", "wp.offer.category.directoryOnly", "newItem.categoryId"],
    ["category_restricted", "wp.offer.category.restricted", "newItem.categoryId"],
    ["category_not_available", "wp.offer.refused.categoryUnavailable", "newItem.categoryId"],
    ["offer_limit_reached", "wp.offer.refused.offerLimit", null],
    ["item_limit_reached", "wp.offer.refused.itemLimit", null],
    ["business_unmanaged", "wp.catalog.refused.unmanaged", null],
    ["idempotency_key_reused", "wp.offer.refused.keyReused", null],
    ["too_large", "wp.offer.refused.tooLarge", "description"],
    ["toString", "wp.offer.err.fallback", null],
    ["unknown", "wp.offer.err.fallback", null],
  ])("words %s and points at its field", (code, key, field) => {
    expect(refusalOf(code)).toEqual({ key, field });
  });
});

describe("inputIdOf", () => {
  it.each([
    ["newItem.name", "offer-newItem-name"],
    ["newItem.attributes", "offer-newItem-attributes"],
    ["priceMaxAmount", "offer-priceMaxAmount"],
    ["batches[3].endTime", "offer-batch-3-endTime"],
    ["batches[9].level", "offer-batch-9-level"],
    // One past the 10 the API allows today: the id still follows, if the setting is raised.
    ["batches[10].level", "offer-batch-10-level"],
    ["batches[3]", null],
    ["newItem.attributes.fabric", "offer-attribute-0"],
    ["attributes.flag", "offer-attribute-3"],
    ["attributes.gone", null],
    ["attributes.__proto__", null],
    ["status", null],
  ])("gives %s the id %s", (field, id) => {
    expect(inputIdOf(field, category, "general")).toBe(id);
  });

  it("draws no detail before a category is chosen, but every fixed field", () => {
    expect(inputIdOf("attributes.flag", null, "general")).toBeNull();
    expect(inputIdOf("newItem.categoryId", null, "general")).toBe("offer-newItem-categoryId");
  });
});

describe("a rental's words (ST-110)", () => {
  const context = { ...english, category: aRentalCategory(), words: "rental" as const };

  it("asks for the rent, and for the price of anything else (BUG-042)", () => {
    const missing = { field: "priceAmount", code: "required_for_price_type" };

    expect(wordsOf(missing, { ...english, category: aRentalCategory() })).toBe("Enter the rent.");
    expect(wordsOf(missing, english)).toBe("Enter the price.");
    expect(wordsOf(missing, { ...english, category: null })).toBe("Enter the price.");
  });

  it("asks for a period, and names the shortest rental's limits", () => {
    expect(wordsOf({ field: "priceUnit", code: "required" }, context)).toBe(
      "Choose hour, day, week or month.",
    );
    expect(wordsOf({ field: "attributes.rental_min", code: "out_of_range" }, context)).toBe(
      "Enter a whole number from 1 to 999.",
    );
  });
});
