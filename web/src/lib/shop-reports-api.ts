import { getWithSession, sendWithSession, type CallGuard } from "@/lib/auth";
import { attempt, shaped, type BranchOutcome } from "@/lib/branches-api";
import type { ReportReason } from "@/lib/report";
import { isNumber, isObject, isText, isTextOrNull } from "@/lib/shape";

// What customers told us is wrong with a business, for its owner (ST-071 design §4; API-70.9,
// API-70.10). Never who said it or in which words, and never a possible fraud (RPT-01.2): the API
// sends none of it.

const REPORTS = "/v1/provider/reports";

/** What a shop is asked about (design §2). */
const REASONS = [
  "WRONG_PHONE",
  "WRONG_LOCATION",
  "WRONG_COVERAGE",
  "WRONG_HOURS",
  "PERMANENTLY_CLOSED",
  "WRONG_PRICE",
  "WRONG_STOCK",
] as const satisfies readonly ReportReason[];
export type ShopReportReason = (typeof REASONS)[number];

export type ShopReport = {
  id: string;
  branchId: string;
  offer: { id: string; title: string } | null;
  reason: ShopReportReason;
  people: number;
  /** A day, "yyyy-MM-dd" in India: the hour would tell a small shop who it was. */
  lastReportedOn: string;
  answerBy: string;
  currentPhone: string | null;
  version: number;
};

export type ShopAnswer = "FIXED" | "RIGHT";

export function readShopReports(
  businessId: string,
  guard: CallGuard,
): Promise<BranchOutcome<ShopReport[]>> {
  return attempt(async () => {
    const query = new URLSearchParams({ businessId });
    const response = await getWithSession(`${REPORTS}?${query}`, guard);
    // One this page has no words for is left out, and staff still have it (CS-17).
    return shaped(await response.json(), isList).items.filter(isShopReport);
  });
}

export function answerShopReport(
  report: Pick<ShopReport, "id" | "version">,
  answer: ShopAnswer,
  guard: CallGuard,
): Promise<BranchOutcome<null>> {
  return attempt(async () => {
    const path = `${REPORTS}/${encodeURIComponent(report.id)}/response`;
    await sendWithSession(path, "POST", { answer }, { "If-Match": `"${report.version}"` }, guard);
    return null;
  });
}

const isList = (value: unknown): value is { items: unknown[] } =>
  isObject(value) && Array.isArray(value.items);

function isShopReport(value: unknown): value is ShopReport {
  return (
    isObject(value) &&
    [value.id, value.branchId, value.lastReportedOn, value.answerBy].every(isText) &&
    REASONS.some((reason) => reason === value.reason) &&
    [value.people, value.version].every(isNumber) &&
    isTextOrNull(value.currentPhone) &&
    (value.offer === null ||
      (isObject(value.offer) && isText(value.offer.id) && isText(value.offer.title)))
  );
}
