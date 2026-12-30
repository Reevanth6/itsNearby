import { describe, expect, it, vi } from "vitest";
import { filterChoicesOf, filterOf, hasFilter, queryOfFilter } from "./catalog-filter";
import { anOffer, aService, daysAgo, NOW } from "./catalog-fixtures";
import {
  checkWords,
  codeWords,
  freshnessWords,
  offerTitle,
  priceInputOf,
  statusWords,
  stockWords,
} from "./catalog-text";
import { attemptOf, isIndefinite, noticeOf, readsAgainAfter } from "./catalog-writes";

// ST-053 slice e1: the catalog's pure rules — what a card says (E-UX4, E-UX17), what it offers
// (D-E6, D-E8, S-77), what the URL may hold (E-UX10, S-78, S-81) and what an answer means (S-75).

vi.mock("@/lib/random-id", () => {
  let count = 0;
  return { randomId: () => `key-${(count += 1)}` };
});

const HOUR_MS = 3_600_000;

describe("freshnessWords (E-UX4, E-UX17)", () => {
  const stamp = (freshness: string, confirmedAt: string | null) => ({ freshness, confirmedAt });

  it("says FRESH with the time, and the full time beside it", () => {
    const words = freshnessWords("en", stamp("FRESH", daysAgo(3)), null, NOW);

    expect(words.text).toBe("Confirmed 3 days ago");
    expect(words.at).toMatch(/2026/);
  });

  it("says under an hour is just now (E-UX17)", () => {
    const at = new Date(NOW - HOUR_MS + 1).toISOString();

    expect(freshnessWords("en", stamp("FRESH", at), null, NOW).text).toBe("Confirmed just now");
  });

  it("says an hour ago is no longer just now", () => {
    const at = new Date(NOW - HOUR_MS).toISOString();

    expect(freshnessWords("en", stamp("FRESH", at), null, NOW).text).not.toMatch(/just now/);
  });

  it("asks to check an AGING value", () => {
    expect(freshnessWords("en", stamp("AGING", daysAgo(10)), null, NOW).text).toBe(
      "Confirmed 10 days ago – check it's still right",
    );
  });

  it.each([
    ["confirmed with no time", stamp("FRESH", null)],
    ["confirmed at an unreadable time", stamp("AGING", "soon")],
    ["UNKNOWN", stamp("UNKNOWN", null)],
    ["a freshness it doesn't know", stamp("NEW", daysAgo(1))],
  ])("says %s is never confirmed", (_, value) => {
    expect(freshnessWords("en", value, null, NOW).text).toBe("Never confirmed");
  });

  it("says STALE is seen by customers too", () => {
    expect(freshnessWords("en", stamp("STALE", daysAgo(90)), null, NOW).text).toBe(
      "Not recently confirmed – customers see it marked so too",
    );
  });

  it("says when an EXPIRED offer ended, or that it ended without a date", () => {
    const ended = freshnessWords("en", stamp("EXPIRED", null), "2026-12-01T18:29:59Z", NOW);

    expect(ended).toEqual({ text: "Ended on 1 Dec 2026 – customers don't see it", at: undefined });
    expect(freshnessWords("en", stamp("EXPIRED", null), null, NOW).text).toBe(
      "Ended – customers don't see it",
    );
    expect(freshnessWords("en", stamp("EXPIRED", null), "later", NOW).text).toBe(
      "Ended – customers don't see it",
    );
  });

  it("speaks Kannada", () => {
    expect(freshnessWords("kn", stamp("UNKNOWN", null), null, NOW).text).not.toBe(
      "Never confirmed",
    );
  });
});

describe("the card's words", () => {
  it("names codes it knows and shows one it doesn't as sent", () => {
    expect(statusWords("en", "EXPIRED")).toBe("Ended");
    expect(statusWords("en", "ARCHIVED")).toBe("ARCHIVED");
    expect(codeWords("en", "wp.catalog.needs.STALE_PRICE", "STALE_PRICE")).toBe(
      "Price needs confirming",
    );
  });

  it("says stock without a status is Not sure", () => {
    expect(stockWords("en", null)).toBe("Not sure");
    expect(stockWords("en", "ON_ORDER")).toBe("More stock on the way");
  });

  it("names every publish check, and one it doesn't know as something to fix", () => {
    expect(checkWords("en", "stock_missing", "general")).toBe("Say whether it's in stock.");
    expect(checkWords("en", "new_check", "stay")).toBe("Something else needs fixing first.");
  });

  it("titles an offer by the branch's own name first, in the page's language", () => {
    const kannada = { titleKn: "ಫ್ಯಾನ್ ಐಟಂ", titleOverrideKn: "ಫ್ಯಾನ್" };
    const both = anOffer({ titleOverride: "Fan", ...kannada });

    expect(offerTitle(both, "en")).toBe("Fan");
    expect(offerTitle(both, "kn")).toBe("ಫ್ಯಾನ್");
    expect(offerTitle(anOffer({ titleKn: "ಫ್ಯಾನ್ ಐಟಂ" }), "kn")).toBe("ಫ್ಯಾನ್ ಐಟಂ");
    expect(offerTitle(anOffer(), "kn")).toBe("Ceiling fan");
  });

  it("prices in the page's language: the Kannada unit when kept, MRP for products only", () => {
    const price = { ...anOffer().price, unit: "month", unitKn: "ತಿಂಗಳು", mrp: 2999 };

    expect(priceInputOf(anOffer({ price }), "kn")).toEqual({
      type: "FIXED",
      amount: 2499,
      maxAmount: null,
      unit: "ತಿಂಗಳು",
      minHours: null,
      mrp: 2999,
    });
    expect(priceInputOf(anOffer({ price }), "en").unit).toBe("month");
    expect(priceInputOf(anOffer({ price: { ...price, unitKn: null } }), "kn").unit).toBe("month");
    expect(priceInputOf(aService({ price }), "en").mrp).toBeNull();
  });
});

describe("the URL's filters (E-UX10, S-78, S-81)", () => {
  const choices = { categoryIds: ["category-1"], isManaged: true, hasStock: true };

  it("takes each filter the page offers", () => {
    const params = new URLSearchParams(
      "status=PAUSED&needs=STALE_STOCK&category=category-1&stock=LOW_STOCK&q=secret&cursor=c",
    );

    expect(filterOf(params, choices)).toEqual({
      status: "PAUSED",
      freshness: "STALE_STOCK",
      categoryId: "category-1",
      stockStatus: "LOW_STOCK",
    });
  });

  it("drops a value the page doesn't offer, and another business's category (S-81)", () => {
    const params = new URLSearchParams("status=GONE&needs=ALL&category=category-9&stock=LOTS");

    expect(filterOf(params, choices)).toEqual({
      status: null,
      freshness: null,
      categoryId: null,
      stockStatus: null,
    });
  });

  it("offers no reconfirm filter to an unmanaged business (D-E6)", () => {
    const unmanaged = { ...choices, isManaged: false };

    expect(filterChoicesOf("freshness", unmanaged)).toEqual([]);
    expect(filterOf(new URLSearchParams("needs=STALE_PRICE"), unmanaged).freshness).toBeNull();
  });

  it("offers no stock filter where nothing listed has stock, and drops one in the URL (BUG-087)", () => {
    const stockless = { ...choices, hasStock: false };

    expect(filterChoicesOf("stockStatus", stockless)).toEqual([]);
    expect(filterChoicesOf("freshness", stockless)).toEqual(["STALE_PRICE", "STALE_DETAILS"]);
    expect(filterOf(new URLSearchParams("needs=STALE_STOCK&stock=LOW_STOCK"), stockless)).toEqual({
      status: null,
      freshness: null,
      categoryId: null,
      stockStatus: null,
    });
  });

  it("writes the filters in a fixed order, never the search", () => {
    const filter = {
      status: null,
      freshness: "STALE_PRICE",
      categoryId: null,
      stockStatus: "IN_STOCK",
      q: "secret",
    };

    expect(queryOfFilter(filter)).toBe("?needs=STALE_PRICE&stock=IN_STOCK");
    expect(queryOfFilter({ ...filter, freshness: null, stockStatus: null })).toBe("");
  });

  it("says whether any filter or search is set", () => {
    const none = { status: null, freshness: null, categoryId: null, stockStatus: null, q: null };

    expect(hasFilter(none)).toBe(false);
    expect(hasFilter({ ...none, q: "  " })).toBe(false);
    expect(hasFilter({ ...none, q: "fan" })).toBe(true);
    expect(hasFilter({ ...none, categoryId: "category-1" })).toBe(true);
  });
});

describe("a write's attempt and answer (S-75, D-E10)", () => {
  it("gives each confirm attempt a new key, its body and the version shown", () => {
    const first = attemptOf("price", anOffer());
    const second = attemptOf("price", anOffer());

    expect(first).toEqual({
      part: "price",
      offer: { id: "offer-1", version: 5 },
      confirm: { body: { fields: ["PRICE"] }, key: expect.any(String) },
    });
    expect(second.confirm?.key).not.toBe(first.confirm?.key);
    expect(attemptOf("details", aService()).confirm?.body).toEqual({
      fields: ["SERVICE_DETAILS"],
    });
    expect(attemptOf("stock", anOffer(), "LOW_STOCK").confirm?.body).toEqual({
      fields: ["STOCK"],
      stockStatus: "LOW_STOCK",
    });
  });

  it.each(["publish", "pause", "delete"] as const)("sends %s without a key", (part) => {
    expect(attemptOf(part, anOffer())).toEqual({
      part,
      offer: { id: "offer-1", version: 5 },
      confirm: null,
    });
  });

  it.each([
    [{ status: "offline" as const }],
    [{ status: "unavailable" as const }],
    [{ status: "lookup-down" as const }],
    [{ status: "rate-limited" as const, retryAfterSeconds: 30 }],
    [{ status: "refused" as const, code: "idempotency_in_progress" }],
  ])("keeps the attempt after no definite answer: %o", (refusal) => {
    expect(isIndefinite(refusal)).toBe(true);
    expect(readsAgainAfter(refusal)).toBe(false);
  });

  it.each([
    [{ status: "conflict" as const }],
    [{ status: "not-found" as const }],
    [{ status: "refused" as const, code: "idempotency_key_reused" }],
    [{ status: "too-large" as const }],
  ])("drops the attempt and reads the row again after %o", (refusal) => {
    expect(isIndefinite(refusal)).toBe(false);
    expect(readsAgainAfter(refusal)).toBe(true);
  });

  it("reads nothing again after a sign-out", () => {
    expect(readsAgainAfter({ status: "signed-out" })).toBe(false);
  });

  it("says each refusal in the row's words, never the API's", () => {
    const checks = [
      { field: "stockStatus", code: "stock_missing" },
      { field: "price", code: "stock_missing" },
      { field: "status", code: "owner_required" },
    ];

    expect(noticeOf({ status: "conflict" })).toEqual({ kind: "changed" });
    expect(noticeOf({ status: "blocked", fields: checks })).toEqual({
      kind: "blocked",
      codes: ["stock_missing", "owner_required"],
    });
    expect(noticeOf({ status: "signed-out" })).toEqual({ kind: "signed-out" });
    expect(noticeOf({ status: "rate-limited", retryAfterSeconds: null })).toEqual({
      kind: "wait",
      seconds: null,
    });
    expect(noticeOf({ status: "refused", code: "business_unmanaged" })).toEqual({
      kind: "refused",
      reason: "unmanaged",
    });
    expect(noticeOf({ status: "refused", code: "idempotency_in_progress" })).toEqual({
      kind: "retry",
    });
    expect(noticeOf({ status: "offline" })).toEqual({ kind: "retry" });
    expect(noticeOf({ status: "refused", code: "idempotency_key_reused" })).toEqual({
      kind: "refused",
      reason: "other",
    });
    expect(noticeOf({ status: "invalid", fields: [] })).toEqual({
      kind: "refused",
      reason: "other",
    });
  });
});
