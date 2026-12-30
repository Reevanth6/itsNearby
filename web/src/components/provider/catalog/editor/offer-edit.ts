import type { AttributeDefinition, OfferCategory } from "@/lib/offer-category";
import { UNKNOWN_STOCK, type ProviderOffer } from "@/lib/offers-api";
import {
  attributesOf,
  batchOf,
  deepFrozen,
  priceOf,
  stockOf,
  textOrNull,
  validUntilOf,
} from "./offer-body";
import {
  kindOf,
  takesBrand,
  withCategory,
  type BatchDraft,
  type ClearedPart,
  type OfferDraft,
  type OfferKind,
} from "./offer-draft";

// Editing an offer (ST-053 slice e3a; design §43.11 items 4 to 6 and 13; D-E3-1, D-E3-2, D-E3-4,
// D-E3-7, S-108): the offer read as a draft, what its category no longer takes cleared and sent,
// the groups changed (by the bodies the create's builders make, so the page and the API agree), a
// PATCH of those groups only, and the rebase on a newer version.

/** The PATCH's groups (§43.3): each is sent whole, or not at all. */
export type EditGroup =
  | "price"
  | "stock"
  | "names"
  | "description"
  | "identity"
  | "details"
  | "batches"
  | "sku"
  | "validUntil";

/** In the form's order (E3-UX2): a summary names them in this order. */
export const EDIT_GROUPS: readonly EditGroup[] = [
  "price",
  "stock",
  "names",
  "description",
  "identity",
  "details",
  "batches",
  "sku",
  "validUntil",
];

/** The offer as read and the draft the form starts from. */
export type EditBase = {
  offer: ProviderOffer;
  category: OfferCategory;
  /** The offer's values as a draft, before its category's rules: what the API holds now. */
  held: OfferDraft;
  /** `held` with what the category no longer takes cleared: what the form shows first. */
  shown: OfferDraft;
  /** What was cleared, for the one cleared line. */
  cleared: readonly ClearedPart[];
  /** Saved details the category no longer asks for, or in a shape it doesn't take (E3-UX8). */
  dropped: number;
  /** D-E3-1: details are sent whatever is typed: some were dropped, or a required one is empty. */
  isDetailsForced: boolean;
};

/** Where a group stands after a rebase (E3-UX4). */
export type Flag = "kept" | "updated" | "landed";

/**
 * D-E8: a category that is gone (404) leaves the offer read-only. Its values are still drawn and
 * its stamps confirmed, by a category of no details that takes nothing.
 */
export function goneCategoryOf(id: string): OfferCategory {
  return {
    id,
    name: "",
    kind: "MIXED",
    path: [],
    rules: {
      allowedPriceTypes: [],
      isStockTracked: false,
      areBatchesAllowed: false,
      isDirectoryOnly: false,
      isRestricted: true,
    },
    attributes: [],
    skipped: 0,
  };
}

/** India has one time zone and no daylight saving: Asia/Kolkata is a fixed UTC+05:30. */
const INDIA_OFFSET_MS = 330 * 60_000;

/** D-E3-7: `draftOf` runs once per base, never on a language switch. */
export function baseOf(offer: ProviderOffer, category: OfferCategory): EditBase {
  const kind = offer.kind as OfferKind;
  const { attributes, dropped } = attributesRead(offer.attributes, category.attributes);
  const held: OfferDraft = {
    kind: category.kind === "MIXED" ? kind : null,
    name: offer.title,
    nameKn: offer.titleKn ?? "",
    brand: offer.brand ?? "",
    model: offer.model ?? "",
    description: offer.description ?? "",
    descriptionKn: offer.descriptionKn ?? "",
    sku: offer.sku ?? "",
    validUntil: offer.validUntil === null ? "" : indiaDayOf(offer.validUntil),
    priceType: offer.price.type,
    amount: numberText(offer.price.amount),
    maxAmount: numberText(offer.price.maxAmount),
    unit: offer.price.unit ?? "",
    unitKn: offer.price.unitKn ?? "",
    minHours: numberText(offer.price.minHours),
    mrp: numberText(offer.price.mrp),
    stockStatus: stockStatusOf(offer),
    stockQuantity: numberText(offer.stock?.quantity ?? null),
    batches: offer.batches.map(batchDraftOf),
    attributes,
  };
  const change = withCategory(held, kind, category, undefined);
  const isRequiredEmpty = category.attributes.some(
    (definition) =>
      !definition.isIdentity && definition.isRequired && !attributes.has(definition.key),
  );
  return {
    offer,
    category,
    held,
    // ST-114, DEC-112: a room or a service saved with a brand keeps it until its owner changes it:
    // to clear it here would change which item this is on the next save, whatever was edited.
    shown: { ...change.draft, brand: held.brand, model: held.model },
    cleared: change.cleared.filter((part) => part !== "brand"),
    dropped,
    isDetailsForced: dropped > 0 || isRequiredEmpty,
  };
}

function stockStatusOf(offer: ProviderOffer): string {
  const status = offer.stock?.status ?? null;
  return status === null || status === UNKNOWN_STOCK ? "" : status;
}

const numberText = (value: number | null) => (value === null ? "" : String(value));

export function indiaDayOf(moment: string): string {
  return new Date(Date.parse(moment) + INDIA_OFFSET_MS).toISOString().slice(0, 10);
}

function batchDraftOf(batch: ProviderOffer["batches"][number]): BatchDraft {
  return {
    days: [...batch.days],
    startTime: batch.startTime,
    endTime: batch.endTime,
    ageGroup: batch.ageGroup ?? "",
    level: batch.level ?? "",
    note: batch.note ?? "",
  };
}

/**
 * S-108: each definition's value read as an own property only, copied by its kind; keys no
 * definition names, and a detail's value of another shape, are counted, never drawn.
 */
function attributesRead(
  values: Record<string, unknown>,
  definitions: readonly AttributeDefinition[],
): { attributes: Map<string, string>; dropped: number } {
  const defined = new Set(definitions.map((definition) => definition.key));
  let dropped = Object.keys(values).filter((key) => !defined.has(key)).length;
  const attributes = new Map<string, string>();
  for (const definition of definitions) {
    if (!Object.hasOwn(values, definition.key)) continue;
    const value = values[definition.key];
    if (value === null) continue;
    const text = attributeTextOf(definition, value);
    if (text !== "") attributes.set(definition.key, text);
    else if (!definition.isIdentity) dropped += 1;
  }
  return { attributes, dropped };
}

function attributeTextOf(definition: AttributeDefinition, value: unknown): string {
  switch (definition.kind) {
    case "NUMBER":
    case "UNIT_NUMBER":
      return typeof value === "number" && Number.isFinite(value) ? String(value) : "";
    case "BOOLEAN":
      return typeof value === "boolean" ? String(value) : "";
    case "ENUM":
      return definition.choices.some((choice) => choice.value === value) ? String(value) : "";
    default:
      return typeof value === "string" ? value : "";
  }
}

/** A group's keys as the PATCH would send them. */
export function groupBodyOf(
  group: EditGroup,
  draft: OfferDraft,
  category: OfferCategory,
): Record<string, unknown> {
  switch (group) {
    case "price":
      return priceOf(draft, kindOf(category, draft));
    case "stock":
      return stockOf(draft);
    case "names":
      return { titleOverride: draft.name.trim(), titleOverrideKn: textOrNull(draft.nameKn) };
    case "description":
      return {
        description: textOrNull(draft.description),
        descriptionKn: textOrNull(draft.descriptionKn),
      };
    case "identity":
      // e3b (§43.3): what makes it this product, as a partial `newItem` over its item (§9.4);
      // never its kind or category, and never `gtin`, which the page doesn't draw.
      return {
        newItem: {
          brand: textOrNull(draft.brand),
          model: textOrNull(draft.model),
          attributes: attributesOf(draft, category.attributes, true),
        },
      };
    case "details":
      return { attributes: attributesOf(draft, category.attributes, false) };
    case "batches":
      return { batches: draft.batches.map(batchOf) };
    case "sku":
      return { sku: textOrNull(draft.sku) };
    case "validUntil":
      return validUntilOf(draft);
  }
}

/** Whether two drafts send the same keys for a group. */
export function isSameGroup(
  group: EditGroup,
  one: OfferDraft,
  other: OfferDraft,
  category: OfferCategory,
): boolean {
  const sent = (draft: OfferDraft) => JSON.stringify(groupBodyOf(group, draft, category));
  return sent(one) === sent(other);
}

/** The groups a Save sends: those that differ from what the API holds, and the forced ones. */
export function changedGroupsOf(base: EditBase, draft: OfferDraft): EditGroup[] {
  return EDIT_GROUPS.filter(
    (group) =>
      (group === "details" && base.isDetailsForced) ||
      !isSameGroup(group, draft, base.held, base.category),
  );
}

/**
 * Whether the brand and model are drawn: where the category takes them, or one is saved or typed.
 * A room or a service saved with one before can still be corrected (DEC-112).
 */
export function drawsBrand(base: Pick<EditBase, "category" | "held">, draft: OfferDraft): boolean {
  const { category, held } = base;
  return (
    takesBrand(category, kindOf(category, draft)) ||
    [held, draft].some(({ brand, model }) => brand !== "" || model !== "")
  );
}

/** The leave guard's question: whether anything differs from what the form first showed. */
export function isTouched(base: EditBase, draft: OfferDraft): boolean {
  return EDIT_GROUPS.some((group) => !isSameGroup(group, draft, base.shown, base.category));
}

/** API-50.5's PATCH: the groups, each whole; a name only in the language that changed (D-E3-4). */
export function patchBodyOf(
  base: EditBase,
  draft: OfferDraft,
  groups: readonly EditGroup[],
): Readonly<Record<string, unknown>> {
  const body: Record<string, unknown> = {};
  for (const group of groups) {
    if (group !== "names") Object.assign(body, groupBodyOf(group, draft, base.category));
    else {
      if (draft.name.trim() !== base.held.name.trim()) body.titleOverride = draft.name.trim();
      if (draft.nameKn.trim() !== base.held.nameKn.trim())
        body.titleOverrideKn = textOrNull(draft.nameKn);
    }
  }
  // D-E3-3: an identity change may point the offer at another item, whose name would replace the
  // title; the names shown are sent with it, so the title stays what the person sees.
  if (groups.includes("identity")) {
    body.titleOverride = draft.name.trim();
    body.titleOverrideKn = textOrNull(draft.nameKn);
  }
  return deepFrozen(body);
}

type AttributeGroup = "details" | "identity";

const GROUP_FIELDS: Readonly<Record<Exclude<EditGroup, "details">, readonly (keyof OfferDraft)[]>> =
  {
    price: ["priceType", "amount", "maxAmount", "unit", "unitKn", "minHours", "mrp"],
    identity: ["brand", "model"],
    stock: ["stockStatus", "stockQuantity"],
    names: ["name", "nameKn"],
    description: ["description", "descriptionKn"],
    batches: ["batches"],
    sku: ["sku"],
    validUntil: ["validUntil"],
  };

/**
 * `target` with one group's values taken from `source`. The details take the details that aren't
 * identity, and identity its own, so each group leaves the other's attributes as they are.
 */
export function withGroup(
  target: OfferDraft,
  source: OfferDraft,
  group: EditGroup,
  category: OfferCategory,
): OfferDraft {
  const fields = group === "details" ? [] : GROUP_FIELDS[group];
  const values = Object.fromEntries(fields.map((field) => [field, source[field]]));
  if (group !== "details" && group !== "identity") return { ...target, ...values };
  return { ...target, ...values, attributes: attributesWith(target, source, group, category) };
}

function attributesWith(
  target: OfferDraft,
  source: OfferDraft,
  group: AttributeGroup,
  category: OfferCategory,
): Map<string, string> {
  const attributes = new Map<string, string>();
  for (const definition of category.attributes) {
    const from = definition.isIdentity === (group === "identity") ? source : target;
    const value = from.attributes.get(definition.key);
    if (value !== undefined) attributes.set(definition.key, value);
  }
  return attributes;
}

/**
 * D-E3, E3-UX4, S-106: the newer version becomes the base. A group the person didn't touch takes
 * the saved values ("updated" when they moved); a touched one keeps what was typed, "landed" when
 * the saved values are the typed ones, "kept" when the saved ones moved. A re-read in another
 * category (D-E3-6) keeps and flags every touched group.
 */
export function rebaseOf(
  previous: EditBase,
  draft: OfferDraft,
  next: EditBase,
): { draft: OfferDraft; flags: ReadonlyMap<EditGroup, Flag> } {
  const isRecategorised = previous.category.id !== next.category.id;
  const flags = new Map<EditGroup, Flag>();
  let rebased = next.shown;
  for (const group of EDIT_GROUPS) {
    const hasMoved = !isSameGroup(group, next.held, previous.held, next.category);
    if (isSameGroup(group, draft, previous.shown, previous.category)) {
      if (hasMoved) flags.set(group, "updated");
      continue;
    }
    rebased = withGroup(rebased, draft, group, next.category);
    if (isRecategorised || (hasMoved && !isSameGroup(group, draft, next.held, next.category)))
      flags.set(group, "kept");
    else if (isSameGroup(group, draft, next.held, next.category)) flags.set(group, "landed");
  }
  return { draft: rebased, flags };
}
