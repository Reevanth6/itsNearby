import type { AttributeDefinition, OfferCategory } from "@/lib/offer-category";
import { isRentalCategory, MAX_SHORTEST_RENTAL, RENTAL_TERMS } from "@/lib/rental";
import { MAX_NOTE_LENGTH } from "./offer-batches";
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
import { isSku, isUnitText, textCodeOf, type TextRule } from "./offer-texts";

// The editor's own checks before anything is sent (ST-053 slice e2; design §41.3 item 11,
// §41.10): what `OfferFieldRules`, `OfferRules`, `BatchRules` and `AttributeRules` check from the
// fields alone, under the API's own field names and codes, so the page and the API's answers
// read the same. The API checks everything again; these spare a round trip.

/** A field's problem, under the API's field path and code. */
export type Problem = { field: string; code: string };

export type CheckContext = {
  category: OfferCategory;
  /** "Save and publish": stock is needed then (`PublishChecks`, `stock_missing`). */
  isPublish: boolean;
  /** On edit: a brand saved before is drawn and checked, whatever the category takes. */
  isEdit?: boolean;
  /** "yyyy-mm-dd" in Asia/Kolkata: the first and last day "valid until" may take (D-E2-8). */
  firstDay: string;
  lastDay: string;
};

/** `OfferFieldRules`' text rules, and `AttributeRules.MaxTextLength`. */
export const TEXT_RULES = {
  name: { field: "newItem.name", minimum: 2, maximum: 150, isRequired: true },
  nameKn: { field: "newItem.nameKn", minimum: 2, maximum: 150 },
  brand: { field: "newItem.brand", minimum: 1, maximum: 60 },
  model: { field: "newItem.model", minimum: 1, maximum: 80 },
  description: { field: "description", minimum: 1, maximum: 2000, allowsLineBreaks: true },
  descriptionKn: { field: "descriptionKn", minimum: 1, maximum: 2000, allowsLineBreaks: true },
  unit: { field: "priceUnit", minimum: 1, maximum: 20 },
  unitKn: { field: "priceUnitKn", minimum: 1, maximum: 20 },
} as const satisfies Record<string, TextRule>;
export const MAX_ATTRIBUTE_TEXT = 100;

export function checkDraft(draft: OfferDraft, context: CheckContext): Problem[] {
  const { category } = context;
  const kind = kindOf(category, draft);
  if (kind === null) return [{ field: "newItem.kind", code: "required" }];
  return [
    ...textProblems(draft, context.isEdit === true || takesBrand(category, kind)),
    ...priceProblems(draft, kind),
    ...(takesStock(category, kind) ? stockProblems(draft, context.isPublish) : []),
    ...(takesBatches(category, kind) ? draft.batches.flatMap(batchProblems) : []),
    ...category.attributes.flatMap((attribute) => attributeProblems(draft, attribute)),
    ...(isRentalCategory(category) ? rentalProblems(draft) : []),
    ...moreProblems(draft, context),
  ];
}

function textProblems(draft: OfferDraft, hasBrand: boolean): Problem[] {
  const names = ["name", "nameKn"] as const;
  const brand = hasBrand ? (["brand", "model"] as const) : [];
  const descriptions = ["description", "descriptionKn"] as const;
  return [...names, ...brand, ...descriptions].flatMap((key) => {
    const code = textCodeOf(draft[key], TEXT_RULES[key]);
    return code === null ? [] : [{ field: TEXT_RULES[key].field, code }];
  });
}

/** `OfferRules.CheckPrice`, for the fields the type takes; the others are sent as null. */
function priceProblems(draft: OfferDraft, kind: OfferDraft["kind"]): Problem[] {
  if (draft.priceType === null) return [{ field: "priceType", code: "required" }];
  const fields = priceFieldsOf(draft.priceType, kind);
  const problems: Problem[] = [];
  const amount = readAmount(draft.amount);
  if (fields.amount) problems.push(...amountProblem("priceAmount", amount, true));
  if (fields.maxAmount) {
    const maximum = readAmount(draft.maxAmount);
    problems.push(...amountProblem("priceMaxAmount", maximum, false));
    if (isAtMost(maximum, amount))
      problems.push({ field: "priceMaxAmount", code: "range_not_above_amount" });
  }
  if (fields.unit) problems.push(...unitProblems(draft));
  if (fields.minHours)
    problems.push(...wholeProblem("priceMinHours", draft.minHours, 1, MAX_MIN_HOURS));
  if (fields.mrp) {
    const mrp = readAmount(draft.mrp);
    problems.push(...amountProblem("mrpAmount", mrp, false));
    if (isBelow(mrp, amount)) problems.push({ field: "mrpAmount", code: "mrp_below_amount" });
  }
  return problems;
}

function amountProblem(field: string, read: NumberRead, isRequired: boolean): Problem[] {
  if (read.status === "empty")
    return isRequired ? [{ field, code: "required_for_price_type" }] : [];
  if (read.status === "invalid") return [{ field, code: "invalid" }];
  return read.status === "out-of-range" ? [{ field, code: "out_of_range" }] : [];
}

const isAtMost = (maximum: NumberRead, amount: NumberRead) =>
  maximum.status === "read" && amount.status === "read" && maximum.value <= amount.value;

const isBelow = (mrp: NumberRead, amount: NumberRead) =>
  mrp.status === "read" && amount.status === "read" && mrp.value < amount.value;

/** A unit of 08 G-1's characters; a Kannada unit only beside an English one (`OfferRules`). */
function unitProblems(draft: OfferDraft): Problem[] {
  const problems: Problem[] = [];
  for (const key of ["unit", "unitKn"] as const) {
    const rule = TEXT_RULES[key];
    const code = textCodeOf(draft[key], rule);
    if (code !== null) problems.push({ field: rule.field, code });
    else if (draft[key].trim() !== "" && !isUnitText(draft[key]))
      problems.push({ field: rule.field, code: "invalid" });
  }
  if (draft.unit.trim() === "" && draft.unitKn.trim() !== "")
    problems.push({ field: "priceUnit", code: "required" });
  return problems;
}

function wholeProblem(field: string, typed: string, minimum: number, maximum: number): Problem[] {
  const read = readWhole(typed, minimum, maximum);
  if (read.status === "invalid") return [{ field, code: "invalid" }];
  return read.status === "out-of-range" ? [{ field, code: "out_of_range" }] : [];
}

/** A quantity needs a status; publishing needs a status (D-E2-3, E2-UX4). */
function stockProblems(draft: OfferDraft, isPublish: boolean): Problem[] {
  const problems = wholeProblem("stockQuantity", draft.stockQuantity, 0, MAX_STOCK_QUANTITY);
  if (draft.stockStatus !== "") return problems;
  if (draft.stockQuantity.trim() !== "")
    return [{ field: "stockStatus", code: "required" }, ...problems];
  return isPublish ? [{ field: "stockStatus", code: "stock_missing" }, ...problems] : problems;
}

/** `BatchRules`: a day at least, both times, the end after the start, a note of 100 at most. */
function batchProblems(batch: BatchDraft, index: number): Problem[] {
  const field = `batches[${index}]`;
  const problems: Problem[] = [];
  if (batch.days.length === 0) problems.push({ field: `${field}.days`, code: "required" });
  // An empty time is the page's own `required` ("Choose a time"); the API says `invalid`.
  if (batch.startTime === "") problems.push({ field: `${field}.startTime`, code: "required" });
  if (batch.endTime === "") problems.push({ field: `${field}.endTime`, code: "required" });
  else if (batch.startTime !== "" && batch.endTime <= batch.startTime)
    problems.push({ field: `${field}.endTime`, code: "invalid" });
  const note = textCodeOf(batch.note, {
    field: `${field}.note`,
    minimum: 1,
    maximum: MAX_NOTE_LENGTH,
  });
  if (note !== null) problems.push({ field: `${field}.note`, code: note });
  return problems;
}

export function attributeField(attribute: AttributeDefinition): string {
  return `${attribute.isIdentity ? "newItem.attributes" : "attributes"}.${attribute.key}`;
}

/** `AttributeRules`: a required one is there, a number is a number, a text is short. */
function attributeProblems(draft: OfferDraft, attribute: AttributeDefinition): Problem[] {
  const field = attributeField(attribute);
  const value = draft.attributes.get(attribute.key) ?? "";
  if (value.trim() === "") return attribute.isRequired ? [{ field, code: "required" }] : [];
  if (attribute.kind === "NUMBER" || attribute.kind === "UNIT_NUMBER") {
    const read = readAttributeNumber(value);
    return read.status === "read"
      ? []
      : [{ field, code: read.status === "invalid" ? "invalid" : "out_of_range" }];
  }
  if (attribute.kind !== "TEXT") return [];
  const code = textCodeOf(value, { field, minimum: 1, maximum: MAX_ATTRIBUTE_TEXT });
  return code === null ? [] : [{ field, code }];
}

/** `RentalRules` (ST-110): the rent's period; a whole shortest rental, and its period with it. */
function rentalProblems(draft: OfferDraft): Problem[] {
  const field = (key: string) => `attributes.${key}`;
  const typed = (key: string) => (draft.attributes.get(key) ?? "").trim();
  const { minimum, minimumPeriod } = RENTAL_TERMS;
  const problems: Problem[] = [];
  if (draft.unit === "") problems.push({ field: "priceUnit", code: "required" });
  const read = readAttributeNumber(typed(minimum));
  if (read.status === "read" && !isShortestRental(read.value))
    problems.push({ field: field(minimum), code: "out_of_range" });
  if (typed(minimum) === "" && typed(minimumPeriod) !== "")
    problems.push({ field: field(minimum), code: "required" });
  if (typed(minimum) !== "" && typed(minimumPeriod) === "")
    problems.push({ field: field(minimumPeriod), code: "required" });
  return problems;
}

const isShortestRental = (count: number) =>
  Number.isInteger(count) && count >= 1 && count <= MAX_SHORTEST_RENTAL;

function moreProblems(draft: OfferDraft, context: CheckContext): Problem[] {
  const problems: Problem[] = [];
  if (draft.sku.trim() !== "" && !isSku(draft.sku))
    problems.push({ field: "sku", code: "invalid" });
  const until = draft.validUntil;
  if (until !== "" && (until < context.firstDay || until > context.lastDay))
    problems.push({ field: "validUntil", code: "out_of_range" });
  return problems;
}
