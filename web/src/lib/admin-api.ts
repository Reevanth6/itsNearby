import { ApiError, getWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { FACTOR_REQUIRED } from "@/lib/staff-factor";

// Admin console reads (ARC-07.3). The API enforces the staff roles (DEC-020 part 5); these pages
// only say what its answer means.

/**
 * A query that found nothing, in one locality (or none) and with one set of filters, over the
 * report's days. Filters are named, never valued, as the API's ZeroResultLog.FilterNames lists
 * them (DEC-020 item 7); empty for a search without them. `localityHidden`: the searches had
 * localities, left out because they were too few or the range too short (DEC-026 item 11, ST-037).
 */
export type ZeroResultQuery = {
  normalizedQuery: string;
  localityId: string | null;
  localityName: string | null;
  localityHidden: boolean;
  filters: string[];
  searchCount: number;
  lastSearchedAt: string;
};

/** Indian calendar days (yyyy-MM-dd), both included. */
export type ZeroResultReport = { from: string; to: string; items: ZeroResultQuery[] };

/** Searches with filters, without them, or both. */
export type FilteredChoice = "all" | "with" | "without";

/** The days asked for (empty means the API's default, the last 7 days) and which searches. */
export type ReportRequest = { from: string; to: string; filtered: FilteredChoice };

export type ReportOutcome =
  | { status: "found"; report: ZeroResultReport }
  | {
      status:
        | "signed-out"
        | "forbidden"
        | "consent-required"
        | "factor-required"
        | "invalid"
        | "unavailable";
    };

/**
 * GET /v1/admin/search/zero-results (DEC-020 part 4): the searches that found nothing most often,
 * by locality and filters, with English locality names. Every failure is an outcome the page
 * explains; an answer of another shape is unavailable, and warned about (CS-17).
 */
export async function readZeroResultReport(request: ReportRequest): Promise<ReportOutcome> {
  const query = new URLSearchParams({ lang: "en" });
  if (request.from !== "") query.set("from", request.from);
  if (request.to !== "") query.set("to", request.to);
  if (request.filtered !== "all") query.set("filtered", String(request.filtered === "with"));
  try {
    const response = await getWithSession(`/v1/admin/search/zero-results?${query}`);
    const body: unknown = await response.json();
    if (isZeroResultReport(body)) return { status: "found", report: body };
    console.warn("Zero-result report answer could not be read");
    reportUnreadable("admin");
    return { status: "unavailable" };
  } catch (error) {
    return outcomeOf(error);
  }
}

function isZeroResultReport(value: unknown): value is ZeroResultReport {
  const report = value as Partial<Record<keyof ZeroResultReport, unknown>> | null;
  return (
    typeof report === "object" &&
    report !== null &&
    typeof report.from === "string" &&
    typeof report.to === "string" &&
    Array.isArray(report.items) &&
    report.items.every(isZeroResultQuery)
  );
}

function isZeroResultQuery(value: unknown): value is ZeroResultQuery {
  const item = value as Partial<Record<keyof ZeroResultQuery, unknown>> | null;
  return (
    typeof item === "object" &&
    item !== null &&
    typeof item.normalizedQuery === "string" &&
    (item.localityId === null || typeof item.localityId === "string") &&
    (item.localityName === null || typeof item.localityName === "string") &&
    typeof item.localityHidden === "boolean" &&
    Array.isArray(item.filters) &&
    item.filters.every((name) => typeof name === "string") &&
    typeof item.searchCount === "number" &&
    typeof item.lastSearchedAt === "string"
  );
}

function outcomeOf(error: unknown): ReportOutcome {
  if (!(error instanceof ApiError)) return { status: "unavailable" };
  switch (error.status) {
    case 401:
      return { status: "signed-out" };
    case 403:
      if (error.code === "consent_required") return { status: "consent-required" };
      // ST-091: staff type their authenticator code on each session, and after 30 idle minutes.
      return { status: error.code === FACTOR_REQUIRED ? "factor-required" : "forbidden" };
    case 400:
      return { status: "invalid" };
    default:
      return { status: "unavailable" };
  }
}
