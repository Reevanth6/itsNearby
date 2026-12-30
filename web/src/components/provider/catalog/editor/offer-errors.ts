import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { AttributeDefinition, OfferCategory } from "@/lib/offer-category";
import { isRentalCategory, MAX_SHORTEST_RENTAL, RENTAL_TERMS } from "@/lib/rental";
import { isolated } from "../catalog-text";
import { MAX_BATCHES, MAX_NOTE_LENGTH } from "./offer-batches";
import { MAX_ATTRIBUTE_TEXT, TEXT_RULES, type Problem } from "./offer-checks";

// The words for each problem the editor or the API names (ST-053 slice e2; design §41.9, §41.10;
// E2-UX5, S-80): a code alone, or a code with a variant by field where the code can't say what to
// do. No value typed is repeated. A code this page never meets falls back to one plain sentence.

/** `AttributeRules.MaxKeys`. */
export const MAX_ATTRIBUTE_KEYS = 30;

export type ErrorContext = {
  /** null before a category is chosen: no detail is named then. */
  category: OfferCategory | null;
  /** Whose words the form speaks (DEC-112). */
  words: BusinessKind;
  locale: Locale;
  /** The last day "valid until" takes, as the page shows dates (D-E2-8). */
  lastDayText: string;
};

const AMOUNTS = new Set(["priceAmount", "priceMaxAmount", "mrpAmount"]);
const UNITS = new Set(["priceUnit", "priceUnitKn"]);
const BATCH = /^batches\[\d+\]\.(days|startTime|endTime|note)$/;
const ATTRIBUTE = /^(?:newItem\.)?attributes\.(.+)$/;
// The copy endpoint's codes (`same_branch`, `source_*`, `item_not_available`, `already_offered`,
// `duplicate`; API-50.11) never come to this page, so they fall back on purpose (§41.10).
/** Codes the page sends right unless what it read is out of date. */
const OUTDATED = new Set(["only_one", "identity_attribute", "not_identity_attribute"]);

/** The sentence for one problem, under its field. */
export function wordsOf(problem: Problem, context: ErrorContext): string {
  const { locale } = context;
  const key = keyOf(problem, context);
  if (typeof key === "string") return tpAs(locale, context.words, key);
  return tp(locale, key.key, key.values);
}

type Words = ProviderCopyKey | { key: ProviderCopyKey; values: Record<string, string | number> };

function keyOf({ field, code }: Problem, context: ErrorContext): Words {
  switch (code) {
    case "required":
      return requiredOf(field, context.category);
    case "invalid":
      return invalidOf(field, context);
    case "too_short":
    case "too_long":
      return lengthOf(field, code, context.category);
    case "too_many":
      return tooManyOf(field);
    case "out_of_range":
      return outOfRangeOf(field, context);
    case "conflict":
      if (field === "sku") return "wp.offer.err.conflict.sku";
      // Only edit draws a conflict at the brand: its 409 on `catalogItemId` (E3-UX6 d).
      if (field === "newItem.brand") return "wp.offer.err.conflict.catalogItemIdEdit";
      return field === "catalogItemId" ? "wp.offer.err.conflict.catalogItemId" : FALLBACK;
    case "owner_required":
      return "wp.catalog.check.owner_required";
    case "required_for_price_type":
      return isRental(context.category)
        ? "wp.offer.err.required_for_price_type.rent"
        : "wp.offer.err.required_for_price_type";
  }
  if (OUTDATED.has(code)) return "wp.offer.err.outdated";
  const own = `wp.offer.err.${code}`;
  return isOwnCode(own) ? own : FALLBACK;
}

const FALLBACK = "wp.offer.err.fallback";

const isRental = (category: OfferCategory | null) =>
  category !== null && isRentalCategory(category);

/** A key of `wp.offer.err.<code>` that is a code's own sentence, not a variant's. */
function isOwnCode(key: string): key is ProviderCopyKey {
  return isProviderCopyKey(key) && !key.slice("wp.offer.err.".length).includes(".");
}

function requiredOf(field: string, category: OfferCategory | null): Words {
  if (field === "newItem.categoryId") return "wp.offer.err.required.category";
  if (field === "newItem.kind") return "wp.offer.err.required.kind";
  if (field === "priceType") return "wp.offer.err.required.priceType";
  if (field === "stockStatus") return "wp.offer.err.required.stockStatus";
  // `RentalRules`: a rent is for a period. `OfferRules`: a Kannada unit only beside an English one.
  if (field === "priceUnit")
    return isRental(category)
      ? "wp.offer.err.required.rentPeriod"
      : "wp.offer.err.required.priceUnit";
  const batchPart = BATCH.exec(field)?.[1];
  if (batchPart === "days") return "wp.offer.err.required.days";
  if (batchPart === "startTime" || batchPart === "endTime") return "wp.offer.err.required.time";
  const attribute = attributeOf(field, category);
  if (attribute === null) return "wp.offer.err.required";
  // S-87: the Taxonomy's label inside a sentence, isolated from the words around it. B12: a choice
  // is chosen, not filled in.
  const isChoice = attribute.kind === "ENUM" || attribute.kind === "BOOLEAN";
  return {
    key: isChoice ? "wp.offer.err.required.attributeChoice" : "wp.offer.err.required.attribute",
    values: { label: isolated(attribute.label) },
  };
}

function invalidOf(field: string, context: ErrorContext): Words {
  if (AMOUNTS.has(field)) return "wp.offer.err.invalid.amount";
  if (UNITS.has(field)) return "wp.offer.err.invalid.unit";
  if (field === "sku") return "wp.offer.err.invalid.sku";
  if (field === "priceMinHours" || field === "stockQuantity" || field === "validUntil")
    return outOfRangeOf(field, context);
  const batchPart = BATCH.exec(field)?.[1];
  if (batchPart === "startTime") return "wp.offer.err.required.time";
  if (batchPart === "endTime") return "wp.offer.err.invalid.batchEnd";
  if (batchPart === "note" || isTextField(field)) return "wp.offer.err.invalid.text";
  const attribute = attributeOf(field, context.category);
  if (attribute?.kind === "NUMBER" || attribute?.kind === "UNIT_NUMBER")
    return "wp.offer.err.invalid.number";
  return attribute?.kind === "TEXT" ? "wp.offer.err.invalid.text" : "wp.offer.err.invalid";
}

function lengthOf(
  field: string,
  code: "too_short" | "too_long",
  category: OfferCategory | null,
): Words {
  const rule = lengthRuleOf(field, category);
  if (rule === null) return "wp.offer.err.invalid";
  return code === "too_short"
    ? { key: "wp.offer.err.too_short", values: { min: rule.minimum } }
    : { key: "wp.offer.err.too_long", values: { max: rule.maximum } };
}

function tooManyOf(field: string): Words {
  if (field === "batches")
    return { key: "wp.offer.err.too_many.batches", values: { max: MAX_BATCHES } };
  return field === "attributes" || field === "newItem.attributes"
    ? { key: "wp.offer.err.too_many.attributes", values: { max: MAX_ATTRIBUTE_KEYS } }
    : "wp.offer.err.invalid";
}

function outOfRangeOf(field: string, context: ErrorContext): Words {
  if (AMOUNTS.has(field)) return "wp.offer.err.out_of_range.amount";
  if (field === "priceMinHours") return "wp.offer.err.out_of_range.minHours";
  if (field === "stockQuantity") return "wp.offer.err.out_of_range.quantity";
  if (field === "validUntil")
    return { key: "wp.offer.err.out_of_range.validUntil", values: { date: context.lastDayText } };
  if (field === `attributes.${RENTAL_TERMS.minimum}`)
    return {
      key: "wp.offer.err.out_of_range.shortestRental",
      values: { max: MAX_SHORTEST_RENTAL },
    };
  return "wp.offer.err.out_of_range";
}

const TEXT_FIELDS: ReadonlyMap<string, { minimum: number; maximum: number }> = new Map(
  Object.values(TEXT_RULES).map((rule) => [rule.field, rule]),
);

function isTextField(field: string): boolean {
  return TEXT_FIELDS.has(field);
}

function lengthRuleOf(field: string, category: OfferCategory | null) {
  const text = TEXT_FIELDS.get(field);
  if (text !== undefined) return text;
  if (BATCH.exec(field)?.[1] === "note") return { minimum: 1, maximum: MAX_NOTE_LENGTH };
  return attributeOf(field, category)?.kind === "TEXT"
    ? { minimum: 1, maximum: MAX_ATTRIBUTE_TEXT }
    : null;
}

function attributeOf(field: string, category: OfferCategory | null): AttributeDefinition | null {
  const key = ATTRIBUTE.exec(field)?.[1];
  return category?.attributes.find((attribute) => attribute.key === key) ?? null;
}

/** A refusal of the whole save (a top-level code, 413): its words, and the field it points to. */
export type Refusal = { key: ProviderCopyKey; field: string | null };

const REFUSALS: Readonly<Record<string, Refusal>> = {
  // `OfferPlanner`: no `errors[]`, so the summary points at the price type itself (D-E2-4).
  price_type_not_allowed: { key: "wp.offer.refused.priceType", field: "priceType" },
  category_directory_only: { key: "wp.offer.category.directoryOnly", field: "newItem.categoryId" },
  category_restricted: { key: "wp.offer.category.restricted", field: "newItem.categoryId" },
  category_not_available: {
    key: "wp.offer.refused.categoryUnavailable",
    field: "newItem.categoryId",
  },
  offer_limit_reached: { key: "wp.offer.refused.offerLimit", field: null },
  item_limit_reached: { key: "wp.offer.refused.itemLimit", field: null },
  business_unmanaged: { key: "wp.catalog.refused.unmanaged", field: null },
  idempotency_key_reused: { key: "wp.offer.refused.keyReused", field: null },
  // The page's own name for a 413, which has no problem body to read a code from.
  too_large: { key: "wp.offer.refused.tooLarge", field: "description" },
};

/** "This couldn't be saved": a refusal that names nothing this page can explain. */
export const FALLBACK_REFUSAL: Refusal = { key: FALLBACK, field: null };

export function refusalOf(code: string): Refusal {
  return Object.hasOwn(REFUSALS, code) ? (REFUSALS[code] as Refusal) : FALLBACK_REFUSAL;
}

/** What the branch or the business has too much of, not what the form's category takes. */
const LIMITS: ReadonlySet<ProviderCopyKey> = new Set([
  "wp.offer.refused.offerLimit",
  "wp.offer.refused.itemLimit",
]);

/** A refusal in the words of the form's category, a limit in the business's own (DEC-112). */
export function refusalWords(
  locale: Locale,
  { key }: Refusal,
  kinds: { form: BusinessKind; business: BusinessKind },
): string {
  return tpAs(locale, LIMITS.has(key) ? kinds.business : kinds.form, key);
}

/** A fixed field's input id: "offer-newItem-name" for "newItem.name". */
export const fieldIdOf = (field: string) => `offer-${field.replaceAll(".", "-")}`;

/** The fields the page draws an input for, each under a fixed id. */
const FIELD_IDS: ReadonlyMap<string, string> = new Map(
  [
    "newItem.categoryId",
    "newItem.kind",
    "newItem.name",
    "newItem.nameKn",
    "newItem.brand",
    "newItem.model",
    "newItem.attributes",
    "attributes",
    "priceType",
    "priceAmount",
    "priceMaxAmount",
    "priceUnit",
    "priceUnitKn",
    "priceMinHours",
    "mrpAmount",
    "stockStatus",
    "stockQuantity",
    "batches",
    "description",
    "descriptionKn",
    "sku",
    "validUntil",
  ].map((field) => [field, fieldIdOf(field)]),
);
const BATCH_INPUT = /^batches\[(\d+)\]\.(days|startTime|endTime|ageGroup|level|note)$/;

/**
 * The id of the input a field's problem is drawn under, so the summary can focus it by script; null
 * for a field the page draws nothing for. An attribute's input is id'd by its index, never by its
 * key (S-90): the key is the Taxonomy's text, not the page's. A room or a service listed already
 * is one of the same name (ST-114, DEC-112), as its form asks for nothing else. The edit page never
 * asks for that field: it draws a listed one at the brand (`edit-fields.ts`), the box it has then.
 */
export function inputIdOf(
  field: string,
  category: OfferCategory | null,
  words: BusinessKind,
): string | null {
  const fixed = FIELD_IDS.get(field);
  if (fixed !== undefined) return fixed;
  if (field === "catalogItemId" && (words === "stay" || words === "service"))
    return fieldIdOf("newItem.name");
  const batch = BATCH_INPUT.exec(field);
  if (batch !== null) return batchInputId(Number(batch[1]), batch[2] as string);
  const key = ATTRIBUTE.exec(field)?.[1];
  const index = category?.attributes.findIndex((attribute) => attribute.key === key) ?? -1;
  return index < 0 ? null : attributeInputId(index);
}

export const attributeInputId = (index: number) => `offer-attribute-${index}`;
export const batchInputId = (index: number, part: string) => `offer-batch-${index}-${part}`;
