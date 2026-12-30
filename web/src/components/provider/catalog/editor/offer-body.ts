import type { AttributeDefinition, OfferCategory } from "@/lib/offer-category";
import {
  kindOf,
  priceFieldsOf,
  takesBatches,
  takesBrand,
  takesStock,
  type BatchDraft,
  type OfferDraft,
} from "./offer-draft";
import {
  MAX_MIN_HOURS,
  MAX_STOCK_QUANTITY,
  readAmount,
  readAttributeNumber,
  readWhole,
  type NumberRead,
} from "./offer-numbers";

// API-50.4's body from a checked draft (ST-053 slice e2; design §41.4 item 12, §41.10; D-E1, D-E14,
// D-E2-3, D-E2-5, S-94, S-95). Built once when Save is pressed and frozen, so a "Try again" sends
// the same bytes with the same key. The price always carries its seven keys, the ones its type
// doesn't take as null; an empty optional field is null, never "" (an empty text is `required`).
// Attribute values sit in objects without a prototype, so no key can reach `Object.prototype`.

/** D-E14: the end of the chosen day in India. */
const END_OF_DAY_IST = "T23:59:59+05:30";

type Body = Readonly<Record<string, unknown>>;

export function createBodyOf(
  draft: OfferDraft,
  category: OfferCategory,
  branchId: string,
  isPublish: boolean,
): Body {
  const kind = kindOf(category, draft);
  // Typed as a product's, then the kind changed: the form no longer draws them.
  const hasBrand = takesBrand(category, kind);
  const body: Record<string, unknown> = {
    branchId,
    newItem: {
      categoryId: category.id,
      kind,
      name: draft.name.trim(),
      nameKn: textOrNull(draft.nameKn),
      brand: hasBrand ? textOrNull(draft.brand) : null,
      model: hasBrand ? textOrNull(draft.model) : null,
      attributes: attributesOf(draft, category.attributes, true),
    },
    description: textOrNull(draft.description),
    descriptionKn: textOrNull(draft.descriptionKn),
    sku: textOrNull(draft.sku),
    ...priceOf(draft, kind),
    attributes: attributesOf(draft, category.attributes, false),
    ...validUntilOf(draft),
    publish: isPublish,
  };
  if (takesStock(category, kind)) Object.assign(body, stockOf(draft));
  if (takesBatches(category, kind)) body.batches = draft.batches.map(batchOf);
  return deepFrozen(body);
}

// The groups' builders, shared by the create body and the edit's PATCH (D-E3-7), so the edit page
// and the API agree on what changed: a group is changed when its built keys differ.

/** "Valid until" as the end of its day in India, or null for no end. */
export function validUntilOf(draft: OfferDraft): Record<string, unknown> {
  return { validUntil: draft.validUntil === "" ? null : `${draft.validUntil}${END_OF_DAY_IST}` };
}

/** The stock's two keys; an empty status is null. */
export function stockOf(draft: OfferDraft): Record<string, unknown> {
  return {
    stockStatus: draft.stockStatus === "" ? null : draft.stockStatus,
    stockQuantity: numberOrNull(readWhole(draft.stockQuantity, 0, MAX_STOCK_QUANTITY)),
  };
}

/** D-E1: all seven keys; the ones the type doesn't take are null. */
export function priceOf(draft: OfferDraft, kind: OfferDraft["kind"]): Record<string, unknown> {
  const fields = priceFieldsOf(draft.priceType, kind);
  const amountIf = (isTaken: boolean, typed: string) =>
    isTaken ? numberOrNull(readAmount(typed)) : null;
  return {
    priceType: draft.priceType,
    priceAmount: amountIf(fields.amount, draft.amount),
    priceMaxAmount: amountIf(fields.maxAmount, draft.maxAmount),
    priceUnit: fields.unit ? textOrNull(draft.unit) : null,
    priceUnitKn: fields.unit ? textOrNull(draft.unitKn) : null,
    priceMinHours: fields.minHours
      ? numberOrNull(readWhole(draft.minHours, 1, MAX_MIN_HOURS))
      : null,
    mrpAmount: amountIf(fields.mrp, draft.mrp),
  };
}

/** The identity attributes or the others, each as its definition's type; empty ones left out. */
export function attributesOf(
  draft: OfferDraft,
  definitions: readonly AttributeDefinition[],
  isIdentity: boolean,
): Record<string, unknown> {
  const values: Record<string, unknown> = Object.create(null) as Record<string, unknown>;
  for (const definition of definitions) {
    if (definition.isIdentity !== isIdentity) continue;
    const typed = (draft.attributes.get(definition.key) ?? "").trim();
    if (typed === "") continue;
    values[definition.key] = attributeValueOf(definition, typed);
  }
  return values;
}

function attributeValueOf(definition: AttributeDefinition, typed: string): unknown {
  switch (definition.kind) {
    case "NUMBER":
    case "UNIT_NUMBER":
      return numberOrNull(readAttributeNumber(typed));
    case "BOOLEAN":
      return typed === "true";
    default:
      return typed;
  }
}

export function batchOf(batch: BatchDraft): Record<string, unknown> {
  return {
    days: [...batch.days],
    startTime: batch.startTime,
    endTime: batch.endTime,
    ageGroup: batch.ageGroup === "" ? null : batch.ageGroup,
    level: batch.level === "" ? null : batch.level,
    note: textOrNull(batch.note),
  };
}

export function textOrNull(typed: string): string | null {
  const trimmed = typed.trim();
  return trimmed === "" ? null : trimmed;
}

/** The JSON number of the two-decimal text the reader kept (D-E19). */
function numberOrNull(read: NumberRead): number | null {
  return read.status === "read" ? Number(read.text) : null;
}

export function deepFrozen<T>(value: T): T {
  if (typeof value === "object" && value !== null) {
    for (const inner of Object.values(value)) deepFrozen(inner);
    Object.freeze(value);
  }
  return value;
}
