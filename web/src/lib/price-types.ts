// 01 §3.5 price types, in the order the filter lists them. A leaf module, so the server-rendered
// category pages can read search answers without importing the results page's client hooks.
export const PRICE_TYPES = ["FIXED", "STARTING_AT", "HOURLY", "QUOTE"] as const;
export type PriceType = (typeof PRICE_TYPES)[number];
