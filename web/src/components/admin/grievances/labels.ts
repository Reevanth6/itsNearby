import { BRAND_NAME } from "@/lib/brand";
import type { GrievanceRefusal, GrievanceSla } from "@/lib/grievance-admin-api";

// Console copy for the grievance queue (ST-080 slice 3b). The console is English only in R0.

/** Due and history times, in Bengaluru time. */
export const DUE = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "medium",
  timeStyle: "short",
});

export const GRIEVANCE_STATUS_LABELS: Readonly<Record<string, string>> = {
  RECEIVED: "Received",
  ACKNOWLEDGED: "Acknowledged",
  IN_PROGRESS: "In progress",
  RESOLVED: "Resolved",
  REJECTED: "Rejected",
};

export const GRIEVANCE_CATEGORY_LABELS: Readonly<Record<string, string>> = {
  CONTENT: "Content",
  PRIVACY: "Privacy",
  ACCOUNT: "Account",
  IMPERSONATION: "Impersonation",
  OTHER: "Other",
};

export const GRIEVANCE_SLA_LABELS: Readonly<Record<GrievanceSla, string>> = {
  ON_TRACK: "on track",
  DUE_SOON: "due soon",
  BREACHED: "overdue",
  MET: "met",
};

export const GRIEVANCE_TARGET_LABELS: Readonly<Record<string, string>> = {
  BUSINESS: "Business",
  BRANCH: "Branch",
  REVIEW: "Review",
  MEDIA: "Photo",
  USER: "User",
};

export const GRIEVANCE_REASON_LABELS: Readonly<Record<string, string>> = {
  CONTENT_REMOVED: "Content removed",
  CONTENT_CORRECTED: "Content corrected",
  ACCOUNT_ACTION: "Action taken on the account",
  DATA_REQUEST_FULFILLED: "Data request fulfilled",
  OTHER_RESOLVED: "Resolved another way",
  NOT_A_VIOLATION: "Not a violation",
  INSUFFICIENT_INFORMATION: "Not enough information",
  DUPLICATE: "Duplicate of another ticket",
  OUT_OF_SCOPE: `Not something ${BRAND_NAME} handles`,
};

export const GRIEVANCE_REFUSAL_TEXT: Readonly<Record<GrievanceRefusal, string>> = {
  "signed-out": "Sign in to continue.",
  forbidden:
    "You don't have the role for this. A ticket about a staff member's account or privacy is " +
    "for a Platform Admin.",
  "factor-required": "Enter your authenticator code to continue.",
  "conflict-of-interest":
    "You raised this ticket, it is about you, or you hold a role on the business it names, so " +
    "another staff member must handle it.",
  "not-found": "This ticket doesn't exist.",
  "held-by-other": "Another staff member has this ticket. Take it over only if they agree.",
  "take-first": "Take the ticket before revealing its contacts.",
  "not-now": "The ticket can't take that step in its current state. Reload it.",
  changed: "The ticket changed since you opened it. Reload it and try again.",
  "not-staff": "Tickets can only go to a moderator or a Platform Admin.",
  invalid: "Something in the form isn't valid. Check the reason and the note.",
  removed: "This ticket's personal data was deleted under the retention rules.",
  "too-many": "You've revealed a lot of contacts in the last hour. Wait a while, then try again.",
  unavailable: "The service isn't answering. Try again in a moment.",
};
