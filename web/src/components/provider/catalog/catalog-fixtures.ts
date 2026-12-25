import type { ProviderOffer } from "@/lib/offers-api";

// ST-053 slice e1: the catalog tests' offers, in API-50.3's shape (ST-060 §9.2).

/** 10:00 am in Bengaluru on the day the tests run in. */
export const NOW = Date.parse("2026-12-21T04:30:00Z");
export const DAY_MS = 86_400_000;
export const daysAgo = (days: number) => new Date(NOW - days * DAY_MS).toISOString();

/** A published fan in a stock-tracked category, its price AGING and its stock FRESH. */
export function anOffer(overrides: Partial<ProviderOffer> = {}): ProviderOffer {
  return {
    id: "offer-1",
    branchId: "branch-1",
    businessId: "business-1",
    catalogItemId: "item-1",
    kind: "PRODUCT",
    categoryId: "category-1",
    title: "Ceiling fan",
    titleKn: null,
    titleOverride: null,
    titleOverrideKn: null,
    brand: "Breeze",
    model: "Hill 1200",
    gtin: null,
    attributes: {},
    description: null,
    descriptionKn: null,
    sku: "FAN-1200",
    status: "PUBLISHED",
    price: {
      type: "FIXED",
      amount: 2499,
      maxAmount: null,
      unit: null,
      unitKn: null,
      minHours: null,
      mrp: null,
      confirmedAt: daysAgo(10),
      freshness: "AGING",
    },
    stock: { status: "IN_STOCK", quantity: 7, confirmedAt: daysAgo(1), freshness: "FRESH" },
    serviceDetails: null,
    availability: null,
    batches: [],
    validUntil: null,
    publishedAt: daysAgo(30),
    version: 5,
    createdAt: daysAgo(30),
    updatedAt: daysAgo(1),
    ...overrides,
  };
}

/** A tailoring service: no stock, its details stamped instead. */
export function aService(overrides: Partial<ProviderOffer> = {}): ProviderOffer {
  return anOffer({
    id: "offer-2",
    kind: "SERVICE",
    title: "Blouse stitching",
    brand: null,
    model: null,
    sku: null,
    price: {
      type: "STARTING_AT",
      amount: 450,
      maxAmount: null,
      unit: "piece",
      unitKn: null,
      minHours: null,
      mrp: null,
      confirmedAt: daysAgo(2),
      freshness: "FRESH",
    },
    stock: null,
    serviceDetails: { confirmedAt: daysAgo(200), freshness: "STALE" },
    ...overrides,
  });
}

/** A scooter for rent (ST-111), confirmed as available yesterday. */
export function aRental(
  availability: Partial<NonNullable<ProviderOffer["availability"]>> = {},
  overrides: Partial<ProviderOffer> = {},
): ProviderOffer {
  const service = aService();
  return aService({
    id: "offer-3",
    title: "Honda Activa",
    price: { ...service.price, type: "FIXED", amount: 400, unit: "day" },
    serviceDetails: { confirmedAt: daysAgo(1), freshness: "FRESH" },
    availability: {
      state: "AVAILABLE",
      availableFrom: null,
      confirmedAt: daysAgo(1),
      currentUntil: daysAgo(-4),
      ...availability,
    },
    ...overrides,
  });
}
