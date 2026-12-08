import { ApiError, getWithSession } from "@/lib/auth";

// Admin console reads (ARC-07.3). The API enforces the staff roles (DEC-020 part 5); these pages
// only say what its answer means.

/** A query that found nothing, in one locality (or none), over the report's days. */
export type ZeroResultQuery = {
  normalizedQuery: string;
  localityId: string | null;
  localityName: string | null;
  searchCount: number;
  lastSearchedAt: string;
};

/** Indian calendar days (yyyy-MM-dd), both included. */
export type ZeroResultReport = { from: string; to: string; items: ZeroResultQuery[] };

/** The days asked for; empty means the API's default (the last 7 days). */
export type DayRange = { from: string; to: string };

export type ReportOutcome =
  | { status: "found"; report: ZeroResultReport }
  | { status: "signed-out" | "forbidden" | "consent-required" | "invalid" | "unavailable" };

/**
 * GET /v1/admin/search/zero-results (DEC-020 part 4): the searches that found nothing most often,
 * by locality, with English locality names. Every failure is an outcome the page explains; an
 * answer of another shape is unavailable, and warned about (CS-17).
 */
export async function readZeroResultReport(range: DayRange): Promise<ReportOutcome> {
  const query = new URLSearchParams({ lang: "en" });
  if (range.from !== "") query.set("from", range.from);
  if (range.to !== "") query.set("to", range.to);
  try {
    const response = await getWithSession(`/v1/admin/search/zero-results?${query}`);
    const body: unknown = await response.json();
    if (isZeroResultReport(body)) return { status: "found", report: body };
    console.warn("Zero-result report answer could not be read");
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
      return { status: error.code === "consent_required" ? "consent-required" : "forbidden" };
    case 400:
      return { status: "invalid" };
    default:
      return { status: "unavailable" };
  }
}
