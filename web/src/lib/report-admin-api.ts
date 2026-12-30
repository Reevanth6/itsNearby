import { getWithSession, sendWithSession } from "@/lib/auth";
import { enforcementRefusalOf, type EnforcementOutcome } from "@/lib/enforcement-api";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { publicOfferOf, type PublicOffer } from "@/lib/public-offers";
import { isNumber, isObject, isText, isTextOrNull } from "@/lib/shape";

// The staff's report cases (ST-071 design §4, API-90.8): the API decides whose turn a case is, who
// may see it, and everything else; these calls only say what an answer means.

const REPORTS = "/v1/admin/reports";

/** The staff's now, with the shop, or closed. */
export const REPORT_VIEWS = ["STAFF", "SHOP", "CLOSED"] as const;
export type ReportView = (typeof REPORT_VIEWS)[number];

export type ReportSummary = {
  id: string;
  businessName: string;
  /** Where the shop is, as customers see it; null when they can't see it now. */
  localityName: string | null;
  offer: { id: string; title: string } | null;
  reason: string;
  people: number;
  /** Why it is the staff's now; null while it is with the shop, and once closed. */
  why: string | null;
  staffFrom: string;
  dueAt: string;
  isOverdue: boolean;
  outcome: string | null;
  closedAt: string | null;
  version: number;
};

export type ReportPage = { items: ReportSummary[]; nextCursor: string | null };
export type ReportCounts = { staff: number; shop: number };

export type ReportedShopNow = {
  name: string;
  locationType: string;
  localityName: string | null;
  address: string | null;
  phone: string | null;
  operationalStatus: string;
};

export type ReportCase = {
  summary: ReportSummary;
  businessId: string;
  branchId: string;
  /** Null when customers can't see the shop now. */
  now: ReportedShopNow | null;
  /** The item it is about, as customers see it now; null when they can't, or for a shop. */
  offerNow: PublicOffer | null;
  shopAnswer: string | null;
  shopAnsweredAt: string | null;
  canAskShop: boolean;
  texts: { at: string; details: string | null }[];
  history: { kind: string; code: string | null; note: string | null; at: string }[];
};

export type ReportOutcome<T> = EnforcementOutcome<T>;

export function listReports(
  view: ReportView,
  cursor: string | null,
): Promise<ReportOutcome<ReportPage>> {
  return attempt(async () => {
    const query = new URLSearchParams({ view, ...(cursor !== null && { cursor }) });
    return shaped(await (await getWithSession(`${REPORTS}?${query}`)).json(), isPage);
  });
}

export function countReports(): Promise<ReportOutcome<ReportCounts>> {
  return attempt(async () =>
    shaped(await (await getWithSession(`${REPORTS}/counts`)).json(), isCounts),
  );
}

export function readReport(id: string): Promise<ReportOutcome<ReportCase>> {
  return attempt(async () => caseOf(await (await getWithSession(pathOf(id))).json()));
}

export function decideReport(
  read: { id: string; version: number },
  decision: { outcome: string; note: string },
): Promise<ReportOutcome<ReportCase>> {
  return act(read, "decision", { outcome: decision.outcome, note: decision.note.trim() });
}

export function askShop(read: { id: string; version: number }): Promise<ReportOutcome<ReportCase>> {
  return act(read, "ask-shop");
}

function act(read: { id: string; version: number }, action: string, body?: unknown) {
  return attempt(async () => {
    const headers = { "If-Match": `"${read.version}"` };
    const response = await sendWithSession(`${pathOf(read.id)}/${action}`, "POST", body, headers);
    return caseOf(await response.json());
  });
}

const pathOf = (id: string) => `${REPORTS}/${encodeURIComponent(id)}`;

async function attempt<T>(call: () => Promise<T>): Promise<ReportOutcome<T>> {
  try {
    return { status: "done", value: await call() };
  } catch (error) {
    return { status: "refused", refusal: enforcementRefusalOf(error) };
  }
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Report answer could not be read");
  reportUnreadable("admin");
  throw new Error("Unexpected report answer");
}

function caseOf(body: unknown): ReportCase {
  const read = shaped(body, isCase);
  return { ...read, offerNow: publicOfferOf(read.offerNow) };
}

const isListOf = (value: unknown, isItem: (item: unknown) => boolean): boolean =>
  Array.isArray(value) && value.every(isItem);

function isSummary(value: unknown): value is ReportSummary {
  return (
    isObject(value) &&
    [value.id, value.businessName, value.reason, value.staffFrom, value.dueAt].every(isText) &&
    [value.localityName, value.why, value.outcome, value.closedAt].every(isTextOrNull) &&
    [value.people, value.version].every(isNumber) &&
    typeof value.isOverdue === "boolean" &&
    (value.offer === null ||
      (isObject(value.offer) && isText(value.offer.id) && isText(value.offer.title)))
  );
}

const isPage = (value: unknown): value is ReportPage =>
  isObject(value) && isListOf(value.items, isSummary) && isTextOrNull(value.nextCursor);

const isCounts = (value: unknown): value is ReportCounts =>
  isObject(value) && isNumber(value.staff) && isNumber(value.shop);

const isNow = (value: unknown): boolean =>
  value === null ||
  (isObject(value) &&
    [value.name, value.locationType, value.operationalStatus].every(isText) &&
    [value.localityName, value.address, value.phone].every(isTextOrNull));

function isCase(value: unknown): value is ReportCase {
  return (
    isObject(value) &&
    isSummary(value.summary) &&
    [value.businessId, value.branchId].every(isText) &&
    isNow(value.now) &&
    (value.offerNow === null || publicOfferOf(value.offerNow) !== null) &&
    [value.shopAnswer, value.shopAnsweredAt].every(isTextOrNull) &&
    typeof value.canAskShop === "boolean" &&
    isListOf(
      value.texts,
      (text) => isObject(text) && isText(text.at) && isTextOrNull(text.details),
    ) &&
    isListOf(
      value.history,
      (event) =>
        isObject(event) &&
        [event.kind, event.at].every(isText) &&
        [event.code, event.note].every(isTextOrNull),
    )
  );
}
