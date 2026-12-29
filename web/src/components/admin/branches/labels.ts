import type { ActorRole, BranchRefusal } from "@/lib/branch-review-api";

// Console copy for the staff checks of flagged branches (ST-051 slice 5; design §29, §31).
// English-first in R0, as the rest of the console. TODO(R0, ST-053): through t().

/** The flag's reason, set by the system (§29: the distance is its own column, not in the label). */
export const REASON_LABELS: Readonly<Record<string, string>> = {
  MOVED_FAR: "Moved far from the current location",
  GPS_FAR_FROM_ADDRESS: "Phone GPS far from the address",
  GPS_UNCHECKED: "Phone GPS not checked (address lookup was down)",
  CHANGE_LIMIT: "4th location change in 30 days",
  PHONE_CHANGE_LIMIT: "4th phone change in 30 days",
};

/** Whether customers can see the branch: words, never a colour alone (WCAG 1.4.1). */
export const STATUS_LABELS: Readonly<Record<string, string>> = {
  PUBLISHED: "Published",
  DRAFT: "Draft (not published)",
  HIDDEN: "Hidden by the owner (not shown to customers)",
  SUSPENDED: "Suspended (not shown to customers)",
};

export const SOURCE_LABELS: Readonly<Record<string, string>> = {
  OWNER_GPS: "Owner's phone GPS",
  GEOCODED_ADDRESS: "Looked up from the address",
};

/** A point placed before the source was recorded (migration 0051). */
export const SOURCE_NOT_RECORDED = "Not recorded";

/** S-17: the role the person who made the change holds now, never who they are. */
export const ACTOR_ROLE_LABELS: Readonly<Record<ActorRole, string>> = {
  OWNER: "The owner",
  BRANCH_MANAGER: "A branch manager",
  NONE: "No role now",
};

/** The staff member's own reason for a decision (S-16, OPS-01.3); the API holds the same lists. */
export const CLEAR_REASON_LABELS: Readonly<Record<string, string>> = {
  LOCATION_CONFIRMED: "The location is right",
  OWNER_CONFIRMED: "The owner confirmed it",
};

export const REJECT_REASON_LABELS: Readonly<Record<string, string>> = {
  LOCATION_NOT_CONFIRMED: "The location couldn't be confirmed",
  SUSPECTED_TAKEOVER: "Looks like a takeover",
  OTHER: "Other",
};

/** The phone flag's only decision (§31, DEC-053 item 1). */
export const PHONES_CONFIRMED = "PHONES_CONFIRMED";

/**
 * How a location decision reads for the branch's status (§29). A PUBLISHED branch's choice goes
 * live; a DRAFT's point was flagged in place; a HIDDEN or SUSPENDED branch's point waits as a
 * published one's does (§31), but customers see neither until it is shown again.
 */
export type LocationVariant = "published" | "unlisted" | "draft";

type VariantCopy = {
  context: string;
  clear: string;
  reject: string;
  confirmClear: string;
  confirmReject: string;
  doneClear: string;
  doneReject: string;
};

/** The sentence under the button once it reads Confirm (§29). */
function confirming(consequence: string): string {
  return `${consequence} Press Confirm to save.`;
}

export const LOCATION_COPY: Readonly<Record<LocationVariant, VariantCopy>> = {
  published: {
    context: "Customers see the current location until you decide.",
    clear: "Use the proposed location",
    reject: "Keep the current location",
    confirmClear: confirming(
      "Customers will see the proposed location straight away, and search will update.",
    ),
    confirmReject: confirming(
      "The proposed location will be dropped and customers keep seeing the current one.",
    ),
    doneClear: "The proposed location is now shown.",
    doneReject: "The current location stays.",
  },
  unlisted: {
    context:
      "This branch isn't shown to customers now. If it's shown again, it uses the location you " +
      "choose.",
    clear: "Use the proposed location",
    reject: "Keep the current location",
    confirmClear: confirming(
      "The proposed location becomes the branch's location. Customers see it if the branch is " +
        "shown again.",
    ),
    confirmReject: confirming("The proposed location will be dropped and the current one stays."),
    doneClear: "The proposed location is now the branch's location.",
    doneReject: "The current location stays.",
  },
  draft: {
    context: "This branch isn't published. It can't be published until you decide.",
    clear: "Accept the location",
    reject: "Remove the flagged location",
    confirmClear: confirming("The owner can publish the branch with this location."),
    confirmReject: confirming(
      "The flagged location will be removed. The owner must set a location again before " +
        "publishing.",
    ),
    doneClear: "The owner can now publish the branch.",
    doneReject: "The flagged location was removed.",
  },
};

export function variantOf(status: string): LocationVariant {
  if (status === "PUBLISHED") return "published";
  return status === "DRAFT" ? "draft" : "unlisted";
}

export const CONTACT_COPY = {
  context:
    "These phones are already shown to customers. Marking this as checked only removes it from " +
    "the list.",
  // Security S-15 and DEC-053 item 5: the remedies are ST-081's, on the business's page.
  takeover:
    "If this looks like a takeover, don't mark it as checked. A Platform Admin can suspend the " +
    "business and lock the account from the business's page.",
  openBusiness: "Open the business",
  action: "Mark as checked",
  confirm: confirming("The phones stay as they are, and this branch leaves the list."),
  done: "This branch is no longer in the list.",
} as const;

export const FORM_COPY = {
  legend: "Decision",
  reason: "Reason",
  chooseReason: "Choose a reason",
  note: "Note for the audit log (staff only)",
  noteHint: "Don't paste phone numbers or addresses.",
  noDecision: "Choose a decision.",
  noReason: "Choose a reason.",
  shortNote: "Say why, in at least 10 characters.",
  save: "Save decision",
  confirm: "Confirm",
  saving: "Saving…",
  saved: "Decision saved",
  back: "Back to branches to check",
} as const;

/** /admin/branches (§29). */
export const LIST_COPY = {
  title: "Branches to check",
  intro: "Shop locations and phone changes that need a staff check, oldest first.",
  guest: "to check branches.",
  bothEmpty: "Nothing to check.",
  more: "Show more",
  loadingMore: "Loading…",
  locations: {
    title: "Shop locations",
    caption: "Shop locations waiting for a check, oldest first",
    columns: [
      "Branch",
      "Business",
      "Status",
      "Reason",
      "Moved",
      "Flagged on",
      "Changes in 30 days",
    ],
    loading: "Loading shop locations…",
    empty: "No shop locations to check.",
  },
  contacts: {
    title: "Phone changes",
    caption: "Phone changes waiting for a check, oldest first",
    columns: ["Branch", "Business", "Phones now shown", "Flagged on", "Changes in 30 days"],
    loading: "Loading phone changes…",
    empty: "No phone changes to check.",
  },
} as const;

export const NONE = "None";
export const NOT_MEASURED = "Not measured";
/** A phone change is recorded only when there was a number: none means it was blanked (05 §4). */
export const NO_LONGER_KEPT = "No longer kept";

/** What each refusal means on a branch page (§29), and what staff can do. */
export const BRANCH_REFUSAL_TEXT: Readonly<Record<BranchRefusal, string>> = {
  "signed-out": "Sign in to continue.",
  forbidden: "You don't have the role for this. Ask a Platform Admin.",
  "factor-required": "Enter your authenticator code to continue.",
  "consent-required": "Accept the current terms to continue.",
  "conflict-of-interest": "You hold a role on this business, so you can't decide its branch.",
  "not-found":
    "This branch no longer needs a check. Someone may have decided it, or the owner archived " +
    "it or changed it back.",
  changed: "The owner changed this branch since you opened it. Reload it and decide again.",
  invalid: "Something in the form isn't valid. Check the decision and the note.",
  unavailable: "The service isn't answering. Try again in a moment.",
};

export const BRANCH_RETRY_LABELS: Readonly<Partial<Record<BranchRefusal, string>>> = {
  unavailable: "Try again",
  changed: "Reload the branch",
};

/** A code with no label shows as itself, so a new API value is never hidden. */
export function labelOf(labels: Readonly<Record<string, string>>, code: string): string {
  return labels[code] ?? code;
}
