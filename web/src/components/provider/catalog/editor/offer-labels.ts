import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { OfferCategory } from "@/lib/offer-category";
import type { PriceType } from "@/lib/price-types";
import { isRentalCategory } from "@/lib/rental";
import { isolated } from "../catalog-text";

// Each field's label as the form draws it, for the error summary's "{field}: {problem}" (ST-053
// slice e2; design §41.9 `summary.entry`, E2-UX12, E2-UX-B1). "Optional" is left out: the entry
// says what to fix, not whether the field may be empty. An attribute's label is the Taxonomy's
// text, isolated (S-87), and found by lookup, never by its key as an id (S-90).

/** The amount's label by the price type, as the price group draws it. */
export const AMOUNT_LABELS: Record<Exclude<PriceType, "QUOTE">, ProviderCopyKey> = {
  FIXED: "wp.offer.price.amount",
  STARTING_AT: "wp.offer.price.amountFrom",
  HOURLY: "wp.offer.price.amountHourly",
};

const FIELD_LABELS: ReadonlyMap<string, ProviderCopyKey> = new Map<string, ProviderCopyKey>([
  ["newItem.categoryId", "wp.offer.category.legend"],
  ["newItem.kind", "wp.offer.kind.legend"],
  ["newItem.name", "wp.offer.name"],
  ["newItem.nameKn", "wp.offer.nameKn"],
  ["newItem.brand", "wp.offer.brand"],
  ["newItem.model", "wp.offer.model"],
  ["priceType", "wp.offer.price.type"],
  ["priceMaxAmount", "wp.offer.price.max"],
  ["priceUnit", "wp.offer.price.unit"],
  ["priceUnitKn", "wp.offer.price.unitKn"],
  ["priceMinHours", "wp.offer.price.minHours"],
  ["mrpAmount", "wp.offer.price.mrp"],
  ["stockStatus", "wp.offer.stock.status"],
  ["stockQuantity", "wp.offer.stock.quantity"],
  ["batches", "wp.offer.batches.legend"],
  ["description", "wp.offer.description"],
  ["descriptionKn", "wp.offer.descriptionKn"],
  ["sku", "wp.offer.sku"],
  ["validUntil", "wp.offer.validUntil"],
]);

/** The words a rental category's form uses for the same fields (ST-110). */
const RENTAL_LABELS: ReadonlyMap<string, ProviderCopyKey> = new Map<string, ProviderCopyKey>([
  ["priceUnit", "wp.rental.per"],
  ["priceAmount", "wp.rental.amount"],
]);

type BatchPart = "days" | "startTime" | "endTime" | "ageGroup" | "level" | "note";
const BATCH_PART_LABELS: Readonly<Record<BatchPart, ProviderCopyKey>> = {
  days: "wp.offer.batch.days",
  startTime: "wp.offer.batch.start",
  endTime: "wp.offer.batch.end",
  ageGroup: "wp.offer.batch.ageGroup",
  level: "wp.offer.batch.level",
  note: "wp.offer.batch.note",
};
const BATCH_PART = /^batches\[(\d+)\]\.(days|startTime|endTime|ageGroup|level|note)$/;
const ATTRIBUTE = /^(?:newItem\.)?attributes\.(.+)$/;

export type LabelContext = {
  category: OfferCategory | null;
  priceType: PriceType | null;
  /** Whose words the form speaks (DEC-112). */
  words: BusinessKind;
  locale: Locale;
};

/** The field's label without "(optional)"; null for a field the form draws no label for. */
export function fieldLabelOf(field: string, context: LabelContext): string | null {
  const { locale } = context;
  const rental =
    context.category !== null && isRentalCategory(context.category)
      ? RENTAL_LABELS.get(field)
      : undefined;
  const key = rental ?? FIELD_LABELS.get(field) ?? amountKeyOf(field, context.priceType);
  if (key !== null) return withoutOptional(tpAs(locale, context.words, key), locale);
  const batch = BATCH_PART.exec(field);
  if (batch !== null)
    return tp(locale, "wp.offer.summary.batchField", {
      n: Number(batch[1]) + 1,
      field: withoutOptional(tp(locale, BATCH_PART_LABELS[batch[2] as BatchPart]), locale),
    });
  const attributeKey = ATTRIBUTE.exec(field)?.[1];
  const attribute = context.category?.attributes.find((item) => item.key === attributeKey);
  return attribute === undefined ? null : isolated(attribute.label);
}

function amountKeyOf(field: string, type: PriceType | null): ProviderCopyKey | null {
  if (field !== "priceAmount") return null;
  return type === null || type === "QUOTE" ? AMOUNT_LABELS.FIXED : AMOUNT_LABELS[type];
}

/** "Brand (optional)" → "Brand", "MRP (₹, optional)" → "MRP (₹)", in either language. */
export function withoutOptional(label: string, locale: Locale): string {
  const word = tp(locale, "wp.offer.field.optional");
  return label.replace(` (${word})`, "").replace(`, ${word})`, ")");
}
