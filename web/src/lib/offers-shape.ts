import { isNumber, isObject, isText, isTextOrNull } from "@/lib/branches-api";
import type {
  OfferBatch,
  OfferPage,
  OfferPrice,
  OfferStamp,
  OfferStock,
  ProviderOffer,
} from "@/lib/offers-api";
import { PRICE_TYPES } from "@/lib/price-types";
import { rentalAvailabilityOf } from "@/lib/rental-availability";

// ST-053 slice e1: API-50.3 to 50.8's offer, checked whole and copied field by field (design
// §38.1 item 3, security S-81), so nothing the API adds later reaches a page unread.

const FRESHNESS = ["FRESH", "AGING", "STALE", "UNKNOWN", "EXPIRED"];

/** Field by field (§38.1 item 3): nothing the API adds later reaches the page unread. */
export function offerOf(body: ProviderOffer): ProviderOffer {
  return {
    id: body.id,
    branchId: body.branchId,
    businessId: body.businessId,
    catalogItemId: body.catalogItemId,
    kind: body.kind,
    categoryId: body.categoryId,
    title: body.title,
    titleKn: body.titleKn,
    titleOverride: body.titleOverride,
    titleOverrideKn: body.titleOverrideKn,
    brand: body.brand,
    model: body.model,
    gtin: body.gtin,
    attributes: { ...body.attributes },
    description: body.description,
    descriptionKn: body.descriptionKn,
    sku: body.sku,
    status: body.status,
    price: priceOf(body.price),
    stock: body.stock === null ? null : stockOf(body.stock),
    serviceDetails: body.serviceDetails === null ? null : stampOf(body.serviceDetails),
    availability: rentalAvailabilityOf(body.availability),
    batches: body.batches.map(batchOf),
    validUntil: body.validUntil,
    publishedAt: body.publishedAt,
    version: body.version,
    createdAt: body.createdAt,
    updatedAt: body.updatedAt,
  };
}

function priceOf(price: OfferPrice): OfferPrice {
  return {
    type: price.type,
    amount: price.amount,
    maxAmount: price.maxAmount,
    unit: price.unit,
    unitKn: price.unitKn,
    minHours: price.minHours,
    mrp: price.mrp,
    confirmedAt: price.confirmedAt,
    freshness: price.freshness,
  };
}

function stockOf(stock: OfferStock): OfferStock {
  return {
    status: stock.status,
    quantity: stock.quantity,
    confirmedAt: stock.confirmedAt,
    freshness: stock.freshness,
  };
}

function stampOf(stamp: OfferStamp): OfferStamp {
  return { confirmedAt: stamp.confirmedAt, freshness: stamp.freshness };
}

function batchOf(batch: OfferBatch): OfferBatch {
  return {
    days: [...batch.days],
    startTime: batch.startTime,
    endTime: batch.endTime,
    ageGroup: batch.ageGroup,
    level: batch.level,
    note: batch.note,
  };
}

const isNumberOrNull = (value: unknown): boolean => value === null || isNumber(value);
const isFreshness = (value: unknown): boolean => isText(value) && FRESHNESS.includes(value);
const isStamp = (value: Record<string, unknown>): boolean =>
  isTextOrNull(value.confirmedAt) && isFreshness(value.freshness);

function isPrice(value: unknown): value is OfferPrice {
  return (
    isObject(value) &&
    isStamp(value) &&
    PRICE_TYPES.some((type) => type === value.type) &&
    ["amount", "maxAmount", "minHours", "mrp"].every((key) => isNumberOrNull(value[key])) &&
    isTextOrNull(value.unit) &&
    isTextOrNull(value.unitKn)
  );
}

function isStock(value: unknown): value is OfferStock {
  return (
    isObject(value) &&
    isStamp(value) &&
    isTextOrNull(value.status) &&
    isNumberOrNull(value.quantity)
  );
}

function isServiceDetails(value: unknown): value is OfferStamp {
  return isObject(value) && isStamp(value);
}

function isBatch(value: unknown): value is OfferBatch {
  return (
    isObject(value) &&
    Array.isArray(value.days) &&
    value.days.every(isText) &&
    isText(value.startTime) &&
    isText(value.endTime) &&
    ["ageGroup", "level", "note"].every((key) => isTextOrNull(value[key]))
  );
}

const TEXTS = ["id", "branchId", "businessId", "catalogItemId", "kind", "categoryId", "title"];
const OPTIONAL_TEXTS = [
  "titleKn",
  "titleOverride",
  "titleOverrideKn",
  "brand",
  "model",
  "gtin",
  "description",
  "descriptionKn",
  "sku",
  "validUntil",
  "publishedAt",
];

export function isProviderOffer(value: unknown): value is ProviderOffer {
  return (
    isObject(value) &&
    TEXTS.every((key) => isText(value[key])) &&
    OPTIONAL_TEXTS.every((key) => isTextOrNull(value[key])) &&
    isText(value.status) &&
    isText(value.createdAt) &&
    isText(value.updatedAt) &&
    isNumber(value.version) &&
    isObject(value.attributes) &&
    isPrice(value.price) &&
    (value.stock === null || isStock(value.stock)) &&
    (value.serviceDetails === null || isServiceDetails(value.serviceDetails)) &&
    Array.isArray(value.batches) &&
    value.batches.every(isBatch)
  );
}

export function isOfferPage(value: unknown): value is OfferPage {
  return (
    isObject(value) &&
    Array.isArray(value.items) &&
    value.items.every(isProviderOffer) &&
    isTextOrNull(value.nextCursor)
  );
}
