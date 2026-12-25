import { ApiError, getWithSession, sendWithSession, type CallGuard } from "@/lib/auth";
import { branchPath, branchRefusalOf, shaped, type BranchOutcome } from "@/lib/branches-api";
import { isOfferPage, isProviderOffer, offerOf } from "@/lib/offers-shape";
import { type PriceType } from "@/lib/price-types";
import type { RentalAvailability } from "@/lib/rental-availability";

// A branch's catalog for the provider pages (ST-053 slice e1; design §38.10, D-E4, D-E5, D-E10,
// D-E12, D-E13; security S-75, S-81): API-50.3 to 50.8 under the page's guard (S-56). Each answer
// is copied field by field to what the pages draw. The version for `If-Match` is always the body's
// `version`: a replay carries no ETag (S-75), and the web can't read one anyway (CORS).

export const OFFERS_PATH = "/v1/provider/offers";
/** API-50.3's page size: a branch holds at most 1,000 offers (D-E11). */
export const OFFER_PAGE_SIZE = 50;
/** API-50.3 refuses a longer search (OfferService.MaxQueryLength). */
export const OFFER_QUERY_MAX_LENGTH = 60;

export const DRAFT = "DRAFT";
export const PUBLISHED = "PUBLISHED";
export const PAUSED = "PAUSED";

export const EXPIRED = "EXPIRED";
export const SUSPENDED = "SUSPENDED";
/** The statuses the list filters by, in the order the page offers them. */
export const OFFER_STATUSES = [DRAFT, PUBLISHED, PAUSED, EXPIRED, SUSPENDED] as const;

export const PRODUCT = "PRODUCT";
export const SERVICE = "SERVICE";

/** 01 §5.3's stock values, in the order the page offers them. */
export const STOCK_STATUSES = ["IN_STOCK", "LOW_STOCK", "OUT_OF_STOCK", "ON_ORDER", "UNKNOWN"];
/** 01 §3.3: "Not sure" is what an unset stock reads as, never a status to save (UX review 12). */
export const UNKNOWN_STOCK = "UNKNOWN";
/** The statuses a provider may save: the list's stock control and the editor's. */
export const STOCK_CHOICES = STOCK_STATUSES.filter((value) => value !== UNKNOWN_STOCK);

export const STALE_PRICE = "STALE_PRICE";
export const STALE_STOCK = "STALE_STOCK";
export const STALE_DETAILS = "STALE_DETAILS";
/** API-50.3's `freshness` values: one at a time (D-E11). */
export const NEEDS_CONFIRMING = [STALE_PRICE, STALE_STOCK, STALE_DETAILS] as const;
/** A rental whose owner has to say whether it can be had (ST-111): the overview's check. */
export const STALE_AVAILABILITY = "STALE_AVAILABILITY";

/** API-50.6's parts. */
export const CONFIRM_PRICE = "PRICE";
export const CONFIRM_STOCK = "STOCK";
export const CONFIRM_DETAILS = "SERVICE_DETAILS";
export const CONFIRM_AVAILABILITY = "AVAILABILITY";

/** A 422's code that is three things (D-E12): blocked with `errors[]`, SUSPENDED, not pausable. */
export const NOT_ALLOWED_CODE = "invalid_state_transition";
export const UNMANAGED_CODE = "business_unmanaged";
export const KEY_REUSED_CODE = "idempotency_key_reused";
export const IN_PROGRESS_CODE = "idempotency_in_progress";

export type OfferPrice = {
  type: PriceType;
  amount: number | null;
  maxAmount: number | null;
  unit: string | null;
  unitKn: string | null;
  minHours: number | null;
  mrp: number | null;
  confirmedAt: string | null;
  freshness: string;
};

/** A product's stock in a stock-tracked category; the quantity is the business's own (S-78). */
export type OfferStock = {
  status: string | null;
  quantity: number | null;
  confirmedAt: string | null;
  freshness: string;
};

/** When a service's details were last confirmed. */
export type OfferStamp = { confirmedAt: string | null; freshness: string };

export type OfferBatch = {
  days: string[];
  startTime: string;
  endTime: string;
  ageGroup: string | null;
  level: string | null;
  note: string | null;
};

/** `ProviderOfferDto` (ST-060 §9.2), as the pages draw it. */
export type ProviderOffer = {
  id: string;
  branchId: string;
  businessId: string;
  catalogItemId: string;
  kind: string;
  categoryId: string;
  title: string;
  titleKn: string | null;
  titleOverride: string | null;
  titleOverrideKn: string | null;
  brand: string | null;
  model: string | null;
  gtin: string | null;
  attributes: Record<string, unknown>;
  description: string | null;
  descriptionKn: string | null;
  sku: string | null;
  status: string;
  price: OfferPrice;
  stock: OfferStock | null;
  serviceDetails: OfferStamp | null;
  /** A rental's (ST-111); null for every other item. */
  availability: RentalAvailability | null;
  batches: OfferBatch[];
  validUntil: string | null;
  publishedAt: string | null;
  version: number;
  createdAt: string;
  updatedAt: string;
};

export type OfferPage = { items: ProviderOffer[]; nextCursor: string | null };

/** API-50.3's filters; `q` and the cursor stay in the page's state, never its URL (S-78). */
export type OfferFilter = {
  status: string | null;
  freshness: string | null;
  categoryId: string | null;
  stockStatus: string | null;
  q: string | null;
};

export const NO_FILTER: OfferFilter = {
  status: null,
  freshness: null,
  categoryId: null,
  stockStatus: null,
  q: null,
};

/** A write's answer; a replay (`Idempotent-Replayed`) may be older than the offer now (D-E4). */
export type Written = { offer: ProviderOffer; isReplayed: boolean };

/** API-50.6's body; STOCK carries a status (ST-060 §7), AVAILABILITY what is said (ST-111). */
export type ConfirmBody = {
  fields: string[];
  stockStatus?: string;
  availability?: string;
  availableFrom?: string;
};

/**
 * What a call came to. `blocked` is a publish refused with its checks (D-E12), `too-large` a 413;
 * a 409's `conflict` on a field reads as `invalid` with that field (D-E13).
 */
export type OfferOutcome<T> =
  | BranchOutcome<T>
  | { status: "blocked"; fields: { field: string; code: string }[] }
  | { status: "too-large" };

export type OfferRefusal = Exclude<OfferOutcome<never>, { status: "found" }>;

type VersionRead = { id: string; version: number };

/** API-50.3: one page of the branch's offers, newest first, filtered as asked (D-E11). */
export function readOffers(
  branchId: string,
  filter: OfferFilter,
  cursor: string | null,
  guard: CallGuard,
): Promise<OfferOutcome<OfferPage>> {
  return attemptOffer(async () => {
    const path = `${branchPath(branchId)}/offers?${queryOf(filter, cursor)}`;
    const body = shaped(await (await getWithSession(path, guard)).json(), isOfferPage);
    return { items: body.items.map(offerOf), nextCursor: body.nextCursor };
  });
}

/** API-50.3's query: `limit`, each filter set, `q` trimmed and never blank, then the cursor. */
export function queryOf(filter: OfferFilter, cursor: string | null): string {
  const query = new URLSearchParams({ limit: String(OFFER_PAGE_SIZE) });
  for (const key of ["status", "freshness", "categoryId", "stockStatus"] as const) {
    const value = filter[key];
    if (value !== null) query.set(key, value);
  }
  const q = filter.q?.trim() ?? "";
  if (q !== "") query.set("q", q);
  if (cursor !== null) query.set("cursor", cursor);
  return query.toString();
}

/** API-50.5 GET: one offer, for a re-read after a 412, a refusal or a replay (D-E10). */
export function readOffer(offerId: string, guard: CallGuard): Promise<OfferOutcome<ProviderOffer>> {
  return attemptOffer(async () => {
    const response = await getWithSession(offerPath(offerId), guard);
    return offerOf(shaped(await response.json(), isProviderOffer));
  });
}

/** API-50.4: one key per attempt, kept with the exact body until a definite answer (D-E5). */
export function createOffer(
  body: Record<string, unknown>,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<OfferOutcome<Written>> {
  return attemptOffer(async () => {
    const headers = { "Idempotency-Key": idempotencyKey };
    return writtenOf(await sendWithSession(OFFERS_PATH, "POST", body, headers, guard));
  });
}

/** API-50.5 PATCH: only the groups changed, each whole (D-E1), at the version read. */
export function updateOffer(
  offer: VersionRead,
  body: Record<string, unknown>,
  guard: CallGuard,
): Promise<OfferOutcome<Written>> {
  return attemptOffer(async () => {
    const response = await sendWithSession(
      offerPath(offer.id),
      "PATCH",
      body,
      ifMatch(offer),
      guard,
    );
    return writtenOf(response);
  });
}

/**
 * API-50.6: "still correct" for a part, always with `If-Match` (S-75: nobody confirms values they
 * didn't see), and one key per attempt.
 */
export function confirmOffer(
  offer: VersionRead,
  body: ConfirmBody,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<OfferOutcome<Written>> {
  return attemptOffer(async () => {
    const headers = { ...ifMatch(offer), "Idempotency-Key": idempotencyKey };
    const path = `${offerPath(offer.id)}/confirm`;
    return writtenOf(await sendWithSession(path, "POST", body, headers, guard));
  });
}

/** API-50.8: publish or pause at the version read; the answer is the whole offer (D-E4). */
export function changeOfferStatus(
  offer: VersionRead,
  change: "publish" | "pause",
  guard: CallGuard,
): Promise<OfferOutcome<ProviderOffer>> {
  return attemptOffer(async () => {
    const path = `${offerPath(offer.id)}/${change}`;
    const response = await sendWithSession(path, "POST", undefined, ifMatch(offer), guard);
    return offerOf(shaped(await response.json(), isProviderOffer));
  });
}

/** API-50.8 DELETE: 204; a retry after a lost answer finds 404 (D-E10). */
export function deleteOffer(offer: VersionRead, guard: CallGuard): Promise<OfferOutcome<null>> {
  return attemptOffer(async () => {
    await sendWithSession(offerPath(offer.id), "DELETE", undefined, ifMatch(offer), guard);
    return null;
  });
}

export function offerPath(offerId: string): string {
  return `${OFFERS_PATH}/${encodeURIComponent(offerId)}`;
}

async function attemptOffer<T>(call: () => Promise<T>): Promise<OfferOutcome<T>> {
  try {
    return { status: "found", value: await call() };
  } catch (error) {
    return offerRefusalOf(error);
  }
}

/** The API's problem as the catalog pages explain it; the rest as the branch pages do. */
export function offerRefusalOf(error: unknown): OfferRefusal {
  if (error instanceof ApiError) {
    const fields = error.fieldErrors.map(({ field, code }) => ({ field, code }));
    if (error.status === 413) return { status: "too-large" };
    if (error.status === 422 && error.code === NOT_ALLOWED_CODE && fields.length > 0)
      return { status: "blocked", fields };
    if (error.status === 409 && fields.length > 0) return { status: "invalid", fields };
  }
  return branchRefusalOf(error);
}

function ifMatch(offer: VersionRead): Record<string, string> {
  return { "If-Match": `"${offer.version}"` };
}

async function writtenOf(response: Response): Promise<Written> {
  const offer = offerOf(shaped(await response.json(), isProviderOffer));
  return { offer, isReplayed: response.headers.get("Idempotent-Replayed") === "true" };
}
