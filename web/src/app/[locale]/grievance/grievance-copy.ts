import { ApiError } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { GrievanceCategory } from "@/lib/grievance-api";

// English copy of the grievance page: English only in R0 (Kannada deferred, DEC-047 Q1).

export const CATEGORY_LABELS: Record<GrievanceCategory, string> = {
  CONTENT: "Something wrong or harmful in a listing, photo or review",
  PRIVACY: "My personal data",
  ACCOUNT: "My account",
  IMPERSONATION: "Someone is pretending to be me or my business",
  OTHER: "Something else",
};

export const STATUS_LABELS: Record<string, string> = {
  RECEIVED: "Received: waiting to be acknowledged",
  ACKNOWLEDGED: "Acknowledged: waiting to be worked on",
  IN_PROGRESS: "Being worked on",
  RESOLVED: "Resolved",
  REJECTED: "Closed without action",
};

/** The time an answer is due, in Bengaluru time: "17 Dec 2026, 2:30 pm". */
export function formatDue(iso: string): string {
  return new Intl.DateTimeFormat("en-IN", {
    dateStyle: "medium",
    timeStyle: "short",
    timeZone: "Asia/Kolkata",
  }).format(new Date(iso));
}

/** A failed submission or lookup, in words; `notFound` is what a lookup's 404 means. */
export function problemText(error: unknown, notFound: string): string {
  if (!(error instanceof ApiError)) return "Something went wrong. Please try again.";
  if (error.status === 0)
    return `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`;
  if (error.status === 404) return notFound;
  if (error.status === 429) return `Too many tries for now. Please try again ${waitText(error)}.`;
  if (error.status === 400) return "Please check the details and try again.";
  return "Something went wrong. Please try again.";
}

/** "in 1 minute", "in 5 minutes", or "later" when the API gave no wait. */
function waitText(error: ApiError): string {
  if (error.retryAfterSeconds === null) return "later";
  const minutes = Math.max(1, Math.ceil(error.retryAfterSeconds / 60));
  return minutes === 1 ? "in 1 minute" : `in ${minutes} minutes`;
}

/** A failed ticket lookup: a malformed number is a miss like any other, one message for all (S-2). */
export function lookupProblemText(error: unknown, notFound: string): string {
  return error instanceof ApiError && error.status === 400
    ? notFound
    : problemText(error, notFound);
}
