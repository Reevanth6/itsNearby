// API-20.1 answers as the API sends them (03 §4.7), for the results page's tests: fields a card
// doesn't carry are left out of the JSON, as the API leaves them out.

export const PLUMBING = { id: "0193b000-0000-7000-8000-000000000011", name: "Plumbing" };
export const FANS = { id: "0193b000-0000-7000-8000-000000000200", name: "Fans" };

type Fields = Record<string, unknown>;

/** An exact offer of a storefront: the card with the most on it. */
export function offerCard(overrides: Fields = {}): Fields {
  return {
    resultKind: "EXACT_OFFER",
    group: "NAMED",
    source: "FIRST_PARTY",
    offerId: "0193c000-0000-7000-8000-000000000001",
    title: "Crompton ceiling fan 1200 mm",
    brand: "Crompton",
    model: "Hill Briz",
    branchId: "0193d000-0000-7000-8000-000000000001",
    businessId: "0193e000-0000-7000-8000-000000000001",
    locationType: "STOREFRONT",
    distanceKm: 1.24,
    categories: [FANS],
    price: {
      type: "FIXED",
      amount: 1899,
      currency: "INR",
      confirmedAt: "2026-12-09T08:00:00Z",
      freshness: "FRESH",
    },
    stock: { status: "IN_STOCK", confirmedAt: "2026-12-09T08:00:00Z", freshness: "FRESH" },
    availabilityConfirmed: true,
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
    rating: { platform: { avg: 4.3, count: 27 } },
    isSponsored: false,
    ...overrides,
  };
}

/** A service-area provider that covers the origin: no distance, "Serves your area" (LOC-05.1). */
export function providerCard(overrides: Fields = {}): Fields {
  return {
    resultKind: "PROVIDER",
    group: "BUSINESS",
    source: "FIRST_PARTY",
    branchId: "0193d000-0000-7000-8000-000000000002",
    businessId: "0193e000-0000-7000-8000-000000000002",
    name: "Sri Lakshmi Plumbing Works",
    locationType: "SERVICE_AREA_ONLY",
    coversYourArea: true,
    categories: [PLUMBING],
    isVerifiedProvider: false,
    managementStatus: "MANAGED",
    isSponsored: false,
    ...overrides,
  };
}

/** `count` provider cards, each of its own branch, named by its place in the list from `from`. */
export function providerCards(count: number, from = 1): Fields[] {
  return Array.from({ length: count }, (_, index) =>
    providerCard({
      branchId: `0193d000-0000-7000-8000-${String(from + index).padStart(12, "0")}`,
      name: `Place ${from + index}`,
    }),
  );
}

/** A shop that may sell the product: never a price, stock or model (SRCH-05.1). */
export function potentialSellerCard(overrides: Fields = {}): Fields {
  return {
    resultKind: "POTENTIAL_SELLER",
    group: "MAY_SELL",
    source: "FIRST_PARTY",
    branchId: "0193d000-0000-7000-8000-000000000003",
    businessId: "0193e000-0000-7000-8000-000000000003",
    name: "Ganesh Electricals",
    locationType: "STOREFRONT",
    distanceKm: 0.85,
    categories: [FANS],
    availabilityConfirmed: false,
    disclaimer: "Product availability not confirmed",
    isVerifiedProvider: false,
    managementStatus: "NEVER_MANAGED",
    isSponsored: false,
    ...overrides,
  };
}

/** A whole answer; `overrides` replaces its top-level fields. */
export function searchAnswer(results: Fields[] = [offerCard()], overrides: Fields = {}): Fields {
  return {
    query: {
      raw: "ceiling fan",
      normalized: "ceiling fan",
      detectedLocale: "en",
      intent: "PRODUCT",
      intentConfidence: 1,
      interpretedLocation: null,
      interpretedCategory: null,
      interpretedBrand: null,
      didYouMean: null,
      uncertain: false,
    },
    location: {
      origin: { lat: 12.935, lon: 77.624 },
      originSource: "DEVICE",
      radiusKm: 5,
      radiusExpandedFromKm: null,
      autoExpanded: false,
      radiusMode: "AUTO",
    },
    results,
    nextCursor: null,
    searchStateId: "state-1",
    meta: { thirdPartyStatus: "DISABLED", attributions: [] },
    notices: [],
    ...overrides,
  };
}
