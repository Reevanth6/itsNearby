import { describe, expect, it } from "vitest";
import type { OfferRefusal } from "@/lib/offers-api";
import { NO_SUMMARY, refusalViewOf } from "./editor-answers";
import { FALLBACK_REFUSAL } from "./offer-errors";

// ST-053 slice e2 (design §41.10 "Saving", D-E2-4, D-E2-5): each definite refusal of a create
// becomes field problems, a refusal of the whole save, a blocked publish, or a state of its own.

const conflict = { field: "catalogItemId", code: "conflict" };
const summaryOf = (refusal: OfferRefusal, isRetry = false) => refusalViewOf(refusal, isRetry);

describe("refusalViewOf", () => {
  it("names the fields the API named", () => {
    const fields = [{ field: "sku", code: "conflict" }, conflict];
    expect(summaryOf({ status: "invalid", fields })).toEqual({
      kind: "summary",
      summary: { ...NO_SUMMARY, problems: fields },
      isCategoryOutdated: false,
    });
  });

  it("says a 409 on the item after Try again most likely landed, and not on a first save", () => {
    expect(summaryOf({ status: "invalid", fields: [conflict] }, true)).toEqual({ kind: "landed" });
    expect(summaryOf({ status: "invalid", fields: [conflict] }).kind).toBe("summary");
    const sku = { status: "invalid", fields: [{ field: "sku", code: "conflict" }] } as const;
    expect(summaryOf(sku, true).kind).toBe("summary");
  });

  it("points a blocked publish's stock check at the stock", () => {
    const fields = [
      { field: "status", code: "stock_missing" },
      { field: "status", code: "owner_required" },
    ];
    expect(summaryOf({ status: "blocked", fields })).toEqual({
      kind: "summary",
      summary: {
        problems: [
          { field: "stockStatus", code: "stock_missing" },
          { field: "status", code: "owner_required" },
        ],
        refusals: [],
        isPublishBlocked: true,
      },
      isCategoryOutdated: false,
    });
  });

  it.each([
    ["price_type_not_allowed", "wp.offer.refused.priceType", false],
    ["category_restricted", "wp.offer.category.restricted", true],
    ["category_directory_only", "wp.offer.category.directoryOnly", true],
    ["category_not_available", "wp.offer.refused.categoryUnavailable", true],
    ["offer_limit_reached", "wp.offer.refused.offerLimit", false],
  ])("refuses the whole save for %s", (code, key, isCategoryOutdated) => {
    const view = summaryOf({ status: "refused", code });
    expect(view).toMatchObject({ kind: "summary", isCategoryOutdated });
    expect(view.kind === "summary" && view.summary.refusals[0]?.key).toBe(key);
  });

  it.each([
    ["a 413", { status: "too-large" }, "wp.offer.refused.tooLarge"],
    ["a 400 naming no field", { status: "invalid", fields: [] }, FALLBACK_REFUSAL.key],
    ["a 404", { status: "not-found" }, FALLBACK_REFUSAL.key],
    ["a 412", { status: "conflict" }, FALLBACK_REFUSAL.key],
  ] as const)("words %s", (_, refusal, key) => {
    const view = summaryOf(refusal as OfferRefusal);
    expect(view.kind === "summary" && view.summary.refusals[0]?.key).toBe(key);
  });

  it("asks a signed-out person to sign in", () => {
    expect(summaryOf({ status: "signed-out" })).toEqual({ kind: "signed-out" });
  });
});
