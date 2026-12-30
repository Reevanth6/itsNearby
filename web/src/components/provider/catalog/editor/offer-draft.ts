import { categoryKindOf, type BusinessKind } from "@/lib/business-kind";
import type { OfferCategory, OfferRules } from "@/lib/offer-category";
import type { PriceType } from "@/lib/price-types";
import { isRentalCategory, rentPeriodsOf } from "@/lib/rental";
import { isStayCategory } from "@/lib/stay";

// What the offer editor holds while a provider types (ST-053 slice e2; design §41.3, §41.10): every
// field as the text typed, so nothing is lost to a parse, and checked and turned into a body only
// on Save. Attributes are kept by their keys in a Map, never as a plain object's keys (S-95).
// Drafts live in component state only: no storage, no URL (S-78).

export const PRODUCT = "PRODUCT";
export const SERVICE = "SERVICE";
export type OfferKind = typeof PRODUCT | typeof SERVICE;

/** A class batch as typed (08 G-3): days as ISO codes, times as "HH:mm", the codes or "". */
export type BatchDraft = {
  days: readonly string[];
  startTime: string;
  endTime: string;
  ageGroup: string;
  level: string;
  note: string;
};

export type OfferDraft = {
  /** A MIXED category's choice; the category's own kind otherwise. */
  kind: OfferKind | null;
  name: string;
  nameKn: string;
  brand: string;
  model: string;
  description: string;
  descriptionKn: string;
  sku: string;
  /** "yyyy-mm-dd" in Asia/Kolkata, or "" for no end. */
  validUntil: string;
  priceType: PriceType | null;
  amount: string;
  maxAmount: string;
  unit: string;
  unitKn: string;
  minHours: string;
  mrp: string;
  stockStatus: string;
  stockQuantity: string;
  batches: readonly BatchDraft[];
  /** TEXT and numbers as typed, BOOLEAN "true" or "false", ENUM its code; "" is not said. */
  attributes: ReadonlyMap<string, string>;
};

export const EMPTY_DRAFT: OfferDraft = {
  kind: null,
  name: "",
  nameKn: "",
  brand: "",
  model: "",
  description: "",
  descriptionKn: "",
  sku: "",
  validUntil: "",
  priceType: null,
  amount: "",
  maxAmount: "",
  unit: "",
  unitKn: "",
  minHours: "",
  mrp: "",
  stockStatus: "",
  stockQuantity: "",
  batches: [],
  attributes: new Map(),
};

export const EMPTY_BATCH: BatchDraft = {
  days: [],
  startTime: "",
  endTime: "",
  ageGroup: "",
  level: "",
  note: "",
};

/** The kind the offer will be: the category's, or a MIXED category's choice (null until made). */
export function kindOf(category: OfferCategory, draft: OfferDraft): OfferKind | null {
  return category.kind === "MIXED" ? draft.kind : category.kind;
}

/** Whose words the form speaks (DEC-112): its category's, and the kind chosen in a MIXED one. */
export const wordsFor = (category: OfferCategory, draft: OfferDraft): BusinessKind =>
  categoryKindOf({ kind: kindOf(category, draft), attributes: category.attributes });

/** AC-e1: the profile's types the kind takes; HOURLY is for services only (01 §5.2). */
export function priceTypesFor(rules: OfferRules, kind: OfferKind): PriceType[] {
  return rules.allowedPriceTypes.filter((type) => type !== "HOURLY" || kind === SERVICE);
}

/** Why a category takes no offer of this kind (§41.3 item 4); null when it takes them. */
export function closedReasonOf(
  category: OfferCategory,
  kind: OfferKind | null,
): "directoryOnly" | "restricted" | "noPriceProduct" | "noPriceService" | null {
  if (category.rules.isDirectoryOnly) return "directoryOnly";
  if (category.rules.isRestricted) return "restricted";
  if (kind === null || priceTypesFor(category.rules, kind).length > 0) return null;
  return kind === PRODUCT ? "noPriceProduct" : "noPriceService";
}

/** The fields a price type takes, as `OfferRules` checks them (D-E2). */
export type PriceFields = {
  amount: boolean;
  maxAmount: boolean;
  unit: boolean;
  minHours: boolean;
  mrp: boolean;
};

export function priceFieldsOf(type: PriceType | null, kind: OfferKind | null): PriceFields {
  const hasAmount = type !== null && type !== "QUOTE";
  return {
    amount: hasAmount,
    maxAmount: type === "STARTING_AT",
    // Owner Q3 (DEC-052 item 3): HOURLY is always per hour.
    unit: type === "FIXED" || type === "STARTING_AT",
    minHours: type === "HOURLY",
    mrp: hasAmount && kind === PRODUCT,
  };
}

/** Stock only for a product whose category tracks it (AC-e7). */
export const takesStock = (category: OfferCategory, kind: OfferKind | null) =>
  kind === PRODUCT && category.rules.isStockTracked;

/** Batches only for a service whose category allows them (AC-e8). */
export const takesBatches = (category: OfferCategory, kind: OfferKind | null) =>
  kind === SERVICE && category.rules.areBatchesAllowed;

/**
 * A brand and a model only for a thing: a product, or an item for rent. A room (ST-114) and a
 * service (DEC-112) have none.
 */
export const takesBrand = (category: OfferCategory, kind: OfferKind | null) =>
  isRentalCategory(category) ? !isStayCategory(category) : kind !== SERVICE;

/** What a change of category cleared, said in one line (E2-UX2). */
export type ClearedPart =
  "kind" | "priceType" | "maxAmount" | "unit" | "mrp" | "stock" | "batches" | "brand" | "details";

/** `detailsCleared`: how many details were cleared, for "2 details" (B14). */
export type CategoryChange = { draft: OfferDraft; cleared: ClearedPart[]; detailsCleared: number };

/**
 * D-E2-6, E2-UX2: a new category keeps the names, the price's amounts and the description, and
 * clears what it doesn't take. A MIXED category takes the kind the offer had (`previousKind`) as
 * its choice. `remembered` is the draft as it was the last time this category was chosen: what is
 * empty now is filled back from it, so choosing the old category again brings the cleared values
 * back.
 */
export function withCategory(
  draft: OfferDraft,
  previousKind: OfferKind | null,
  next: OfferCategory,
  remembered: OfferDraft | undefined,
): CategoryChange {
  const base = remembered === undefined ? draft : refill(draft, remembered);
  const kind = next.kind === "MIXED" ? (base.kind ?? previousKind) : next.kind;
  const keepsType =
    base.priceType === null ||
    (kind !== null && priceTypesFor(next.rules, kind).includes(base.priceType));
  // ST-110: a rent has one amount, for an hour, a day, a week or a month.
  const isRental = isRentalCategory(next);
  const keepsUnit = !isRental || rentPeriodsOf(next).some((period) => period === base.unit);
  const keepsMrp = kind !== SERVICE;
  const keepsBrand = takesBrand(next, kind);
  const keepsStock = takesStock(next, kind);
  const keepsBatches = takesBatches(next, kind);
  const defined = new Set(next.attributes.map((attribute) => attribute.key));
  const attributes = new Map([...base.attributes].filter(([key]) => defined.has(key)));
  const cleared: ClearedPart[] = [];
  if (draft.kind !== null && next.kind !== "MIXED" && next.kind !== draft.kind)
    cleared.push("kind");
  if (!keepsType) cleared.push("priceType");
  if (isRental && base.maxAmount !== "") cleared.push("maxAmount");
  if (!keepsUnit && base.unit !== "") cleared.push("unit");
  if (!keepsMrp && base.mrp !== "") cleared.push("mrp");
  if (!keepsStock && (base.stockStatus !== "" || base.stockQuantity !== "")) cleared.push("stock");
  if (!keepsBatches && base.batches.length > 0) cleared.push("batches");
  if (!keepsBrand && (base.brand !== "" || base.model !== "")) cleared.push("brand");
  const detailsCleared = [...base.attributes].filter(
    ([key, value]) => !defined.has(key) && value !== "",
  ).length;
  if (detailsCleared > 0) cleared.push("details");
  return {
    draft: {
      ...base,
      kind: next.kind === "MIXED" ? kind : null,
      priceType: (keepsType ? base.priceType : null) ?? (isRental ? "FIXED" : null),
      maxAmount: isRental ? "" : base.maxAmount,
      unit: keepsUnit ? base.unit : "",
      unitKn: keepsUnit ? base.unitKn : "",
      mrp: keepsMrp ? base.mrp : "",
      stockStatus: keepsStock ? base.stockStatus : "",
      stockQuantity: keepsStock ? base.stockQuantity : "",
      batches: keepsBatches ? base.batches : [],
      brand: keepsBrand ? base.brand : "",
      model: keepsBrand ? base.model : "",
      attributes,
    },
    cleared,
    detailsCleared,
  };
}

/** The parts this draft has empty, taken from the remembered one. */
function refill(draft: OfferDraft, remembered: OfferDraft): OfferDraft {
  const pick = (value: string, old: string) => (value === "" ? old : value);
  const typed = [...draft.attributes].filter(([, value]) => value !== "");
  return {
    ...draft,
    kind: draft.kind ?? remembered.kind,
    brand: pick(draft.brand, remembered.brand),
    model: pick(draft.model, remembered.model),
    priceType: draft.priceType ?? remembered.priceType,
    maxAmount: pick(draft.maxAmount, remembered.maxAmount),
    unit: pick(draft.unit, remembered.unit),
    unitKn: pick(draft.unitKn, remembered.unitKn),
    mrp: pick(draft.mrp, remembered.mrp),
    stockStatus: pick(draft.stockStatus, remembered.stockStatus),
    stockQuantity: pick(draft.stockQuantity, remembered.stockQuantity),
    batches: draft.batches.length === 0 ? remembered.batches : draft.batches,
    attributes: new Map([...remembered.attributes, ...typed]),
  };
}
