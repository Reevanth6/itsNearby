import { describe, expect, it } from "vitest";
import { aService, anOffer } from "../catalog-fixtures";
import { blockedSummaryOf, editProblemsOf, editRefusalOf, readOnlyOf } from "./edit-answers";
import { aCategory, aServiceCategory, FIRST_DAY, LAST_DAY } from "./editor-fixtures";
import { baseOf, goneCategoryOf } from "./offer-edit";

// ST-053 slice e3a (design §43.11 items 3, 6, 11, 13 and 14; D-E3, D-E3-2, D-E3-6, S-105): what a
// refused write means, the page's checks on the groups sent, and when the offer is read-only.

const window = { firstDay: FIRST_DAY, lastDay: LAST_DAY };
const fan = (overrides: Parameters<typeof anOffer>[0] = {}) =>
  anOffer({ attributes: { fabric: "COTTON_SILK" }, ...overrides });

describe("a refused write on the edit page", () => {
  it("re-reads after a 412 or no answer, but not after a 429", () => {
    expect(editRefusalOf({ status: "conflict" })).toEqual({ kind: "conflict" });
    expect(editRefusalOf({ status: "offline" })).toEqual({ kind: "lost" });
    expect(editRefusalOf({ status: "refused", code: "idempotency_in_progress" })).toEqual({
      kind: "lost",
    });
    expect(editRefusalOf({ status: "rate-limited", retryAfterSeconds: 5 })).toEqual({
      kind: "summary",
      summary: expect.objectContaining({ refusals: [{ key: "wp.common.tryLater", field: null }] }),
    });
  });

  it("S-105: a lock found now re-reads and locks; a category's code reads the category too", () => {
    expect(editRefusalOf({ status: "refused", code: "business_unmanaged" })).toEqual({
      kind: "locked",
      reason: "unmanaged",
    });
    expect(editRefusalOf({ status: "refused", code: "invalid_state_transition" })).toEqual({
      kind: "locked",
      reason: "not-allowed",
    });
    expect(editRefusalOf({ status: "refused", code: "category_restricted" })).toEqual({
      kind: "locked",
      reason: "category",
    });
  });

  it("D-E3-4: draws `titleOverride` at the name; an empty 400 is one plain sentence", () => {
    const refusal = editRefusalOf({
      status: "invalid",
      fields: [{ field: "titleOverride", code: "too_short" }],
    });
    expect(refusal).toMatchObject({
      summary: { problems: [{ field: "newItem.name", code: "too_short" }] },
    });
    expect(editRefusalOf({ status: "invalid", fields: [] })).toMatchObject({
      summary: { refusals: [{ key: "wp.offer.err.fallback" }] },
    });
  });

  it("names the rest: signed out, not found, a 413, another code, a blocked publish", () => {
    expect(editRefusalOf({ status: "signed-out" })).toEqual({ kind: "signed-out" });
    expect(editRefusalOf({ status: "not-found" })).toEqual({ kind: "not-found" });
    expect(editRefusalOf({ status: "too-large" })).toMatchObject({
      summary: { refusals: [{ key: "wp.offer.refused.tooLarge" }] },
    });
    expect(editRefusalOf({ status: "refused", code: "item_limit_reached" })).toMatchObject({
      summary: { refusals: [{ key: "wp.offer.refused.itemLimit" }] },
    });
    expect(editRefusalOf({ status: "blocked", fields: [] })).toMatchObject({
      summary: { refusals: [{ key: "wp.offer.err.fallback" }] },
    });
  });

  it("AC-e10: a blocked publish's checks point at the field that fixes them", () => {
    expect(
      blockedSummaryOf([
        { field: "", code: "stock_missing" },
        { field: "validUntil", code: "valid_until_passed" },
      ]),
    ).toEqual({
      problems: [
        { field: "stockStatus", code: "stock_missing" },
        { field: "validUntil", code: "valid_until_passed" },
      ],
      refusals: [],
      isPublishBlocked: true,
    });
  });
});

describe("the page's checks on what is sent (D-E3-2)", () => {
  it("doesn't refuse an ended offer's SKU fix for its past end date", () => {
    const base = baseOf(
      fan({ status: "EXPIRED", validUntil: "2026-01-10T18:29:59Z" }),
      aCategory(),
    );
    const sku = { ...base.shown, sku: "FAN-2" };
    expect(editProblemsOf({ base, draft: sku, isPublish: false, ...window })).toEqual([]);
    const date = { ...base.shown, validUntil: "2026-02-01" };
    expect(editProblemsOf({ base, draft: date, isPublish: false, ...window })).toEqual([
      { field: "validUntil", code: "out_of_range" },
    ]);
  });

  it("needs a stock status for a published offer, or to publish, whatever is sent", () => {
    const noStock = fan({
      stock: { status: null, quantity: null, confirmedAt: null, freshness: "UNKNOWN" },
    });
    const published = baseOf(noStock, aCategory());
    const draft = { ...published.shown, sku: "FAN-2" };
    expect(editProblemsOf({ base: published, draft, isPublish: false, ...window })).toEqual([
      { field: "stockStatus", code: "stock_missing" },
    ]);
    const paused = baseOf({ ...noStock, status: "PAUSED" }, aCategory());
    const typed = { ...paused.shown, sku: "FAN-2" };
    expect(editProblemsOf({ base: paused, draft: typed, isPublish: false, ...window })).toEqual([]);
    expect(editProblemsOf({ base: paused, draft: typed, isPublish: true, ...window })).toEqual([
      { field: "stockStatus", code: "stock_missing" },
    ]);
  });

  it("checks a changed name, but never the identity e3a doesn't send", () => {
    const base = baseOf(fan({ brand: "x".repeat(70) }), aCategory());
    const draft = { ...base.shown, name: "F" };
    expect(editProblemsOf({ base, draft, isPublish: false, ...window })).toEqual([
      { field: "newItem.name", code: "too_short" },
    ]);
  });
});

describe("read-only (D-E6, D-E8, S-105)", () => {
  it("is read-only when SUSPENDED, or its category is gone, closed or of another kind", () => {
    expect(readOnlyOf({ base: baseOf(fan({ status: "SUSPENDED" }), aCategory()) })).toBe(
      "suspended",
    );
    expect(readOnlyOf({ base: baseOf(fan(), goneCategoryOf("category-1")) })).toBe("category");
    const directory = aCategory({ rules: { ...aCategory().rules, isDirectoryOnly: true } });
    expect(readOnlyOf({ base: baseOf(fan(), directory) })).toBe("category");
    expect(readOnlyOf({ base: baseOf(fan(), aServiceCategory()) })).toBe("category");
    expect(
      readOnlyOf({ base: baseOf(aService(), aServiceCategory({ kind: "MIXED" })) }),
    ).toBeNull();
    expect(readOnlyOf({ base: baseOf(fan(), aCategory()) })).toBeNull();
  });
});
