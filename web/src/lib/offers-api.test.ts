import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { anOffer, aService } from "@/components/provider/catalog/catalog-fixtures";
import { ApiError, type CallGuard } from "@/lib/auth";
import {
  changeOfferStatus,
  confirmOffer,
  createOffer,
  deleteOffer,
  NO_FILTER,
  offerRefusalOf,
  queryOf,
  readOffer,
  readOffers,
  updateOffer,
} from "./offers-api";
import { isProviderOffer } from "./offers-shape";

// ST-053 slice e1 (design §38.10, D-E4, D-E5, D-E10 to D-E13; security S-75, S-81): the catalog
// client, its headers, its query, its refusals and the shape checks that make another answer
// unavailable.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body: unknown,
        headers?: Record<string, string>,
        guard?: unknown,
      ) => Promise<Response>
    >(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

function json(body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), {
    headers: { "Content-Type": "application/json", ...headers },
  });
}

const guard: CallGuard = { signal: new AbortController().signal, userId: "user-1" };
const at = { id: "o/1", version: 5 };

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  vi.spyOn(console, "warn").mockImplementation(() => {});
});
afterEach(() => {
  vi.restoreAllMocks();
});

describe("readOffers (API-50.3)", () => {
  it("reads one page of the branch's offers, with the filters asked for", async () => {
    auth.getWithSession.mockResolvedValue(
      json({ items: [anOffer(), aService()], nextCursor: "c2" }),
    );

    const outcome = await readOffers(
      "b/1",
      { ...NO_FILTER, status: "DRAFT", q: " fan " },
      null,
      guard,
    );

    expect(outcome).toEqual({
      status: "found",
      value: { items: [anOffer(), aService()], nextCursor: "c2" },
    });
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/provider/branches/b%2F1/offers?limit=50&status=DRAFT&q=fan",
      guard,
    );
  });

  it("copies each offer field by field: nothing the API adds reaches the page", async () => {
    const extra = { ...anOffer(), privateNote: "x", price: { ...anOffer().price, cost: 1 } };
    auth.getWithSession.mockResolvedValue(json({ items: [extra], nextCursor: null }));

    const outcome = await readOffers("b1", NO_FILTER, null, guard);

    expect(outcome).toEqual({ status: "found", value: { items: [anOffer()], nextCursor: null } });
  });

  it("says a page of another shape is unavailable", async () => {
    auth.getWithSession.mockResolvedValue(json({ items: [{ id: "o1" }], nextCursor: null }));

    expect(await readOffers("b1", NO_FILTER, null, guard)).toEqual({ status: "unavailable" });
  });
});

describe("queryOf (D-E11)", () => {
  it("sends the limit, each filter set, the trimmed search and the cursor, in that order", () => {
    const filter = {
      status: "PAUSED",
      freshness: "STALE_PRICE",
      categoryId: "c1",
      stockStatus: "LOW_STOCK",
      q: "  hill ",
    };

    expect(queryOf(filter, "next")).toBe(
      "limit=50&status=PAUSED&freshness=STALE_PRICE&categoryId=c1&stockStatus=LOW_STOCK" +
        "&q=hill&cursor=next",
    );
  });

  it.each([
    ["blank", "   "],
    ["empty", ""],
  ])("never sends a %s search", (_, q) => {
    expect(queryOf({ ...NO_FILTER, q }, null)).toBe("limit=50");
  });
});

describe("readOffer (API-50.5 GET)", () => {
  it("reads one offer by its id", async () => {
    auth.getWithSession.mockResolvedValue(json(aService()));

    expect(await readOffer("o/1", guard)).toEqual({ status: "found", value: aService() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/provider/offers/o%2F1", guard);
  });

  it("says an offer it can't see is not found (S-81)", async () => {
    auth.getWithSession.mockRejectedValue(new ApiError(404, "not_found", null));

    expect(await readOffer("o1", guard)).toEqual({ status: "not-found" });
  });
});

describe("the writes", () => {
  it("creates with its Idempotency-Key and tells a fresh answer from a replay (D-E5)", async () => {
    auth.sendWithSession.mockResolvedValueOnce(json(anOffer()));
    auth.sendWithSession.mockResolvedValueOnce(json(anOffer(), { "Idempotent-Replayed": "true" }));

    const first = await createOffer({ newItem: { name: "Fan" } }, "key-1", guard);
    const again = await createOffer({ newItem: { name: "Fan" } }, "key-1", guard);

    expect(first).toEqual({ status: "found", value: { offer: anOffer(), isReplayed: false } });
    expect(again).toEqual({ status: "found", value: { offer: anOffer(), isReplayed: true } });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/offers",
      "POST",
      { newItem: { name: "Fan" } },
      { "Idempotency-Key": "key-1" },
      guard,
    );
  });

  it("updates at the version read (If-Match)", async () => {
    auth.sendWithSession.mockResolvedValue(json(anOffer({ version: 6 })));

    const outcome = await updateOffer(at, { sku: "A1" }, guard);

    expect(outcome).toEqual({
      status: "found",
      value: { offer: anOffer({ version: 6 }), isReplayed: false },
    });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/offers/o%2F1",
      "PATCH",
      { sku: "A1" },
      { "If-Match": '"5"' },
      guard,
    );
  });

  it("confirms with If-Match and the attempt's key, always both (S-75)", async () => {
    auth.sendWithSession.mockResolvedValue(json(anOffer({ version: 6 })));

    await confirmOffer(at, { fields: ["PRICE"] }, "key-2", guard);

    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/offers/o%2F1/confirm",
      "POST",
      { fields: ["PRICE"] },
      { "If-Match": '"5"', "Idempotency-Key": "key-2" },
      guard,
    );
  });

  it.each(["publish", "pause"] as const)("%ss at the version read", async (change) => {
    auth.sendWithSession.mockResolvedValue(json(anOffer({ status: "PAUSED", version: 6 })));

    const outcome = await changeOfferStatus(at, change, guard);

    expect(outcome).toEqual({ status: "found", value: anOffer({ status: "PAUSED", version: 6 }) });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `/v1/provider/offers/o%2F1/${change}`,
      "POST",
      undefined,
      { "If-Match": '"5"' },
      guard,
    );
  });

  it("deletes at the version read (204)", async () => {
    auth.sendWithSession.mockResolvedValue(new Response(null, { status: 204 }));

    expect(await deleteOffer(at, guard)).toEqual({ status: "found", value: null });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/provider/offers/o%2F1",
      "DELETE",
      undefined,
      { "If-Match": '"5"' },
      guard,
    );
  });

  it("says a 412 is a conflict, for the page to read the offer again (D-E10)", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "version_conflict", null));

    expect(await deleteOffer(at, guard)).toEqual({ status: "conflict" });
  });
});

describe("offerRefusalOf (D-E12, D-E13)", () => {
  const fields = [{ field: "stockStatus", code: "stock_missing" }];

  it("says a publish refused with its checks is blocked", () => {
    const error = new ApiError(422, "invalid_state_transition", null, fields);

    expect(offerRefusalOf(error)).toEqual({ status: "blocked", fields });
  });

  it("says invalid_state_transition without checks is a refusal (SUSPENDED, not pausable)", () => {
    expect(offerRefusalOf(new ApiError(422, "invalid_state_transition", null))).toEqual({
      status: "refused",
      code: "invalid_state_transition",
    });
  });

  it("names a 409's field as invalid (a SKU or an item already here)", () => {
    const conflict = [{ field: "sku", code: "conflict" }];

    expect(offerRefusalOf(new ApiError(409, "conflict", null, conflict))).toEqual({
      status: "invalid",
      fields: conflict,
    });
  });

  it("says a 413 is too large", () => {
    expect(offerRefusalOf(new ApiError(413, "payload_too_large", null))).toEqual({
      status: "too-large",
    });
  });

  it("leaves the rest to the branch pages' mapping", () => {
    expect(offerRefusalOf(new ApiError(409, "offer_limit_reached", null))).toEqual({
      status: "refused",
      code: "offer_limit_reached",
    });
    expect(offerRefusalOf(new ApiError(422, "business_unmanaged", null, fields))).toEqual({
      status: "invalid",
      fields,
    });
    expect(offerRefusalOf(new Error("boom"))).toEqual({ status: "unavailable" });
  });
});

describe("isProviderOffer", () => {
  const breaks: [string, (offer: Record<string, unknown>) => void][] = [
    ["a missing id", (offer) => delete offer.id],
    ["a number title", (offer) => (offer.title = 1)],
    ["a number brand", (offer) => (offer.brand = 1)],
    ["no status", (offer) => delete offer.status],
    ["no createdAt", (offer) => delete offer.createdAt],
    ["no updatedAt", (offer) => delete offer.updatedAt],
    ["a text version", (offer) => (offer.version = "5")],
    ["no attributes", (offer) => (offer.attributes = null)],
    ["no price", (offer) => (offer.price = null)],
    ["an unknown price type", (offer) => (offer.price = { ...anOffer().price, type: "BARTER" })],
    ["a text amount", (offer) => (offer.price = { ...anOffer().price, amount: "1" })],
    ["a number unit", (offer) => (offer.price = { ...anOffer().price, unit: 1 })],
    ["a number Kannada unit", (offer) => (offer.price = { ...anOffer().price, unitKn: 1 })],
    ["an unknown freshness", (offer) => (offer.price = { ...anOffer().price, freshness: "NEW" })],
    ["a number stamp", (offer) => (offer.price = { ...anOffer().price, confirmedAt: 1 })],
    ["a stock of another shape", (offer) => (offer.stock = { status: 1 })],
    ["a stock text quantity", (offer) => (offer.stock = { ...anOffer().stock, quantity: "7" })],
    ["no stock stamp", (offer) => (offer.stock = { status: null, quantity: null })],
    ["a stock that isn't an object", (offer) => (offer.stock = "IN_STOCK")],
    ["details of another shape", (offer) => (offer.serviceDetails = { freshness: 1 })],
    ["details that aren't an object", (offer) => (offer.serviceDetails = "FRESH")],
    ["no batches", (offer) => (offer.batches = null)],
  ];

  it.each(breaks)("refuses %s", (_, change) => {
    const offer: Record<string, unknown> = { ...anOffer() };
    change(offer);

    expect(isProviderOffer(offer)).toBe(false);
  });

  it("refuses what isn't an object", () => {
    expect(isProviderOffer("offer")).toBe(false);
  });

  const batch = { days: ["MON"], startTime: "17:00", endTime: "18:00", ageGroup: null };
  it.each([
    ["not an object", "batch"],
    ["days not a list", { ...batch, days: "MON", level: null, note: null }],
    ["a number day", { ...batch, days: [1], level: null, note: null }],
    ["no start", { ...batch, startTime: null, level: null, note: null }],
    ["no end", { ...batch, endTime: 1, level: null, note: null }],
    ["a number note", { ...batch, level: null, note: 1 }],
  ])("refuses a batch with %s", (_, wrong) => {
    expect(isProviderOffer({ ...aService(), batches: [wrong] })).toBe(false);
  });

  it("takes a service's batches, copied", async () => {
    const batches = [{ ...batch, level: "BEGINNER", note: "Bring cloth" }];
    auth.getWithSession.mockResolvedValue(json({ ...aService(), batches }));

    expect(await readOffer("o1", guard)).toEqual({
      status: "found",
      value: aService({ batches }),
    });
  });

  it("takes a service's details stamp, and a product without stock", () => {
    expect(isProviderOffer(aService())).toBe(true);
    expect(isProviderOffer(anOffer({ stock: null }))).toBe(true);
  });
});
