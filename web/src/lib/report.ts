import { apiBaseUrl } from "@/lib/api";
import { problemOf } from "@/lib/api-problem";
import { apiFetch } from "@/lib/faults/steps";
import type { LocationType, PublicBranch } from "@/lib/profile-api";
import { randomId } from "@/lib/random-id";
import { isObject } from "@/lib/shape";
import { timeoutSignal } from "@/lib/timeout";

// "Report wrong info" as a customer sends it (ST-071 design §1, §3; API-70.7; DEC-093). It goes
// without a session, and with an id made for reports alone: nothing in it can lead to a person.

export const FRAUD = "SUSPICIOUS_BEHAVIOR";
export const OTHER = "OTHER";
export type ReportReason =
  | "WRONG_PHONE"
  | "WRONG_LOCATION"
  | "WRONG_COVERAGE"
  | "WRONG_HOURS"
  | "PERMANENTLY_CLOSED"
  | "WRONG_PRICE"
  | "WRONG_STOCK"
  | typeof FRAUD
  | typeof OTHER;

/** What can be wrong with a shop's page: where it is, or where it goes, by its kind. */
export function shopReasonsOf(
  branch: Pick<PublicBranch, "locationType" | "operationalStatus">,
): ReportReason[] {
  const places: Record<LocationType, ReportReason[]> = {
    STOREFRONT: ["WRONG_LOCATION"],
    SERVICE_AREA_ONLY: ["WRONG_COVERAGE"],
    HYBRID: ["WRONG_LOCATION", "WRONG_COVERAGE"],
  };
  const isClosed = branch.operationalStatus === "PERMANENTLY_CLOSED";
  return [
    "WRONG_PHONE",
    ...places[branch.locationType],
    "WRONG_HOURS",
    ...(isClosed ? [] : (["PERMANENTLY_CLOSED"] as const)),
    FRAUD,
    OTHER,
  ];
}

export const OFFER_REASONS: readonly ReportReason[] = ["WRONG_PRICE", "WRONG_STOCK", FRAUD, OTHER];

/** Someone at the shop can put it right: it is managed, and not closed for good (§2). */
export const canShopAnswer = (
  branch: Pick<PublicBranch, "managementStatus" | "operationalStatus">,
): boolean =>
  branch.managementStatus === "MANAGED" && branch.operationalStatus !== "PERMANENTLY_CLOSED";

/** Staff alone read these, and can't judge one without words (02 SCR-MC-11). */
export const isStaffOnly = (reason: ReportReason): boolean => reason === FRAUD || reason === OTHER;

/** The API's limits on the text (`ReportValidation`). */
export const MIN_DETAILS = 10;
export const MAX_DETAILS = 500;

export type NewReport = {
  branchId: string;
  offerId?: string;
  reason: ReportReason;
  details?: string;
};

export type ReportAnswer =
  | { status: "taken"; isShopAsked: boolean }
  /** The shop or item isn't public any more. */
  | { status: "gone" }
  | { status: "limited" }
  | { status: "offline" }
  | { status: "failed" };

const TIMEOUT_MS = 10_000;

/** Sent twice, it is one report: the API knows the same device and changes its words (§2). */
export async function sendReport(report: NewReport): Promise<ReportAnswer> {
  let response: Response;
  try {
    response = await apiFetch(`${apiBaseUrl()}/v1/reports`, {
      method: "POST",
      // No cookie and no token: whoever is signed in stays out of it.
      credentials: "omit",
      headers: { "Content-Type": "application/json", "X-Device-Id": reportDeviceId() },
      body: JSON.stringify(report),
      signal: timeoutSignal(TIMEOUT_MS),
    });
  } catch {
    return { status: "offline" };
  }
  if (response.ok) {
    const body: unknown = await response.json().catch(() => null);
    return { status: "taken", isShopAsked: isObject(body) && body.isShopAsked === true };
  }
  const { status } = await problemOf(response);
  return { status: status === 404 ? "gone" : status === 429 ? "limited" : "failed" };
}

export const REPORT_DEVICE_KEY = "itsnearby.reportDeviceId";
let memoryId: string | undefined;

/**
 * Tells one person's reports from another's, for the day's limit. Never the id that signing in and
 * grievances send (auth.ts): those lead to an account or to a contact.
 */
function reportDeviceId(): string {
  try {
    const stored = localStorage.getItem(REPORT_DEVICE_KEY);
    if (stored) return stored;
    const created = randomId();
    localStorage.setItem(REPORT_DEVICE_KEY, created);
    return created;
  } catch {
    return (memoryId ??= randomId());
  }
}
