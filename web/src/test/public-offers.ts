// ST-066: an offer card of API-21.1 and API-21.2 as the API sends it.
export const apiOffer = (overrides: Record<string, unknown> = {}) => ({
  id: "offer-1",
  title: "Ceiling fan",
  categoryId: "category-1",
  brand: "Crompton",
  model: "Hill Briz",
  price: {
    type: "FIXED",
    amount: 2499,
    currency: "INR",
    confirmedAt: "2026-12-13T08:00:00Z",
    freshness: "FRESH",
  },
  stock: { status: "IN_STOCK", confirmedAt: "2026-12-13T08:00:00Z", freshness: "FRESH" },
  images: [],
  ...overrides,
});

export const apiOffers = (count: number, from = 1) =>
  Array.from({ length: count }, (_, index) =>
    apiOffer({ id: `offer-${from + index}`, title: `Fan ${from + index}` }),
  );
