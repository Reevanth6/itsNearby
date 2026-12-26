import type { EnforcementRefusal } from "@/lib/enforcement-api";
import { indiaDate } from "@/lib/hours-text";
import type { ReportSummary } from "@/lib/report-admin-api";
import { labelOf, REFUSAL_TEXT } from "../enforcement/labels";

// The words of the staff's report pages (ST-071 design §6), which are English only, as the rest of
// the console.

export const REPORTS_PATH = "/admin/reports";
export const reportPath = (id: string) => `${REPORTS_PATH}/${encodeURIComponent(id)}`;

export const VIEW_LABELS = {
  STAFF: "Needs you",
  SHOP: "With the shop",
  CLOSED: "Closed",
} as const;

export const REASON_LABELS: Readonly<Record<string, string>> = {
  WRONG_PHONE: "Phone number",
  WRONG_LOCATION: "Address",
  WRONG_COVERAGE: "Area",
  WRONG_HOURS: "Opening hours",
  PERMANENTLY_CLOSED: "Closed for good",
  WRONG_PRICE: "Price",
  WRONG_STOCK: "Not sold here",
  SUSPICIOUS_BEHAVIOR: "May be a fraud",
  OTHER: "Something else",
};

/** Why a case is the staff's (`ReportWhys`), but for `PEOPLE_DISAGREE`, which counts them. */
const WHY_LABELS: Readonly<Record<string, string>> = {
  STAFF_ONLY: "Only you see it: the shop isn't told",
  NOBODY_TO_ASK: "Nobody manages this shop",
  NO_ANSWER: "No answer from the shop in 3 days",
  SHOP_ANSWERED: "The shop has answered",
  REPORTED_AGAIN: "Reported again after the shop's answer",
};
export const whyText = (why: string, people: number): string =>
  why === "PEOPLE_DISAGREE"
    ? `${people} people say so. The shop says it is right`
    : labelOf(WHY_LABELS, why);

export const OUTCOME_LABELS: Readonly<Record<string, string>> = {
  NOTHING_WRONG: "Nothing is wrong",
  FIXED: "The shop fixed it",
  STAFF_ACTED: "We acted: suspended or hidden",
  NOT_GENUINE: "Not a real report",
  SHOP_FIXED: "The shop says it fixed it",
  SHOP_SAYS_RIGHT: "The shop says it is right",
};
/** What staff may choose, in this order. */
export const STAFF_OUTCOMES = ["NOTHING_WRONG", "FIXED", "STAFF_ACTED", "NOT_GENUINE"] as const;

export const ANSWER_LABELS: Readonly<Record<string, string>> = {
  FIXED: "“I have fixed it.”",
  RIGHT: "“It is right.”",
};

export const EVENT_LABELS: Readonly<Record<string, string>> = {
  SHOP_ASKED: "The shop was asked",
  STAFF_ASKED_SHOP: "We asked the shop again",
  SHOP_ANSWERED: "The shop answered",
  REOPENED: "Reported again",
  STAFF_CLOSED: "We closed it",
};

/** The API's limit on the note (`ReportValidation.MaxNoteLength`). */
export const MAX_NOTE = 1000;

export const REPORT_REFUSALS: Readonly<Record<EnforcementRefusal, string>> = {
  ...REFUSAL_TEXT,
  "conflict-of-interest":
    "You have, or had, a part in this business. Another staff member must handle it.",
  changed: "This changed since you opened it, or can't be done now. Reload the page to see it.",
};

const DAY_MS = 86_400_000;

/** How near an open case's deadline is, by the date in India; null when it is after tomorrow. */
export function nearnessOf(
  { isOverdue, dueAt }: ReportSummary,
  now: number,
): { tone: "bad" | "careful"; text: string } | null {
  if (isOverdue) return { tone: "bad", text: "Overdue" };
  const dueOn = indiaDate(new Date(dueAt)).date;
  if (dueOn === indiaDate(new Date(now)).date) return { tone: "bad", text: "Today" };
  const isTomorrow = dueOn === indiaDate(new Date(now + DAY_MS)).date;
  return isTomorrow ? { tone: "careful", text: "Tomorrow" } : null;
}
