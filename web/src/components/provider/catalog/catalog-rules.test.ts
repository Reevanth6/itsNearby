import { describe, expect, it, vi } from "vitest";
import {
  canOpenBranch,
  cardActionsOf,
  catalogRightsOf,
  type CatalogRights,
} from "./catalog-access";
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
import { aBusiness } from "../fixtures";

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
    expect(checkWords("en", "stock_missing")).toBe("Say whether it's in stock.");
    expect(checkWords("en", "new_check")).toBe("Something else needs fixing first.");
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

const owner: CatalogRights = { canEdit: true, canPublish: true, isManaged: true };

describe("catalogRightsOf and canOpenBranch (S-77, D-E6)", () => {
  it.each([
    ["an owner", ["OWNER"], { ...owner }, true],
    ["a branch manager", ["BRANCH_MANAGER"], { ...owner, canPublish: false }, true],
    ["a catalog editor", ["CATALOG_EDITOR"], { ...owner, canPublish: false }, false],
    ["a draft's creator", ["DRAFT_CREATOR"], { ...owner, canPublish: false }, true],
    ["a role it doesn't know", ["VIEWER"], { ...owner, canEdit: false, canPublish: false }, false],
  ])("reads %s's rights from API-40.4's roles", (_, roles, rights, opensBranch) => {
    const business = aBusiness({ roles, permissions: [] });

    expect(catalogRightsOf(business)).toEqual(rights);
    expect(canOpenBranch(business)).toBe(opensBranch);
  });

  it.each([
    ["unverified", { verificationStatus: "PENDING" }],
    ["unmanaged", { managementStatus: "UNMANAGED" }],
  ])("says an %s business isn't managed", (_, change) => {
    expect(catalogRightsOf(aBusiness(change)).isManaged).toBe(false);
  });
});

describe("cardActionsOf (D-E6, D-E8, E-UX5)", () => {
  it("offers a published product's price, stock, pause and delete", () => {
    expect(cardActionsOf(anOffer(), owner, "open")).toEqual({
      confirmPrice: true,
      confirmDetails: false,
      saveStock: true,
      publish: "no",
      pause: true,
      remove: true,
    });
  });

  it("offers no price confirm for a FRESH price", () => {
    const fresh = anOffer({ price: { ...anOffer().price, freshness: "FRESH" } });

    expect(cardActionsOf(fresh, owner, "open").confirmPrice).toBe(false);
  });

  it("offers a stale service's details confirm, never a FRESH one's", () => {
    expect(cardActionsOf(aService(), owner, "open").confirmDetails).toBe(true);
    const fresh = aService({ serviceDetails: { confirmedAt: daysAgo(1), freshness: "FRESH" } });
    expect(cardActionsOf(fresh, owner, "open").confirmDetails).toBe(false);
    expect(cardActionsOf(aService(), owner, "open").saveStock).toBe(false);
  });

  it("offers nothing on a SUSPENDED offer, not even delete", () => {
    expect(cardActionsOf(anOffer({ status: "SUSPENDED" }), owner, "open")).toEqual({
      confirmPrice: false,
      confirmDetails: false,
      saveStock: false,
      publish: "no",
      pause: false,
      remove: false,
    });
  });

  it("offers an unmanaged business pause and delete only (D-E6)", () => {
    const unmanaged = { ...owner, isManaged: false };

    expect(cardActionsOf(anOffer(), unmanaged, "open")).toEqual({
      confirmPrice: false,
      confirmDetails: false,
      saveStock: false,
      publish: "no",
      pause: true,
      remove: true,
    });
    expect(cardActionsOf(anOffer({ status: "DRAFT" }), unmanaged, "open").publish).toBe("no");
  });

  it.each(["DRAFT", "PAUSED"])("publishes a %s offer, the owner only", (status) => {
    const offer = anOffer({ status });

    expect(cardActionsOf(offer, owner, "open").publish).toBe("yes");
    expect(cardActionsOf(offer, owner, "unknown").publish).toBe("yes");
    expect(cardActionsOf(offer, { ...owner, canPublish: false }, "open").publish).toBe(
      "owner-only",
    );
    expect(cardActionsOf(offer, owner, "closed").publish).toBe("no");
    expect(cardActionsOf(offer, { ...owner, canEdit: false }, "open").publish).toBe("no");
  });

  it("never publishes an ended offer: it renews first", () => {
    expect(cardActionsOf(anOffer({ status: "EXPIRED" }), owner, "open").publish).toBe("no");
  });

  it("offers a role it doesn't know nothing to change", () => {
    expect(cardActionsOf(anOffer(), { ...owner, canEdit: false }, "open")).toEqual({
      confirmPrice: false,
      confirmDetails: false,
      saveStock: false,
      publish: "no",
      pause: false,
      remove: false,
    });
  });
});

describe("the URL's filters (E-UX10, S-78, S-81)", () => {
  const choices = { categoryIds: ["category-1"], isManaged: true };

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
