import type { EnforcementChange, EnforcementRefusal } from "@/lib/enforcement-api";

// Console copy for finding, suspending and locking (ST-081 slice 3; design §7; UX-AD-03).
// English-first in R0, as the rest of the console. TODO(R0, ST-053): through t().

export const BUSINESSES_PATH = "/admin/businesses";
export const USERS_PATH = "/admin/users";

export function staffBusinessPath(id: string): string {
  return `${BUSINESSES_PATH}/${encodeURIComponent(id)}`;
}

export function staffUserPath(id: string): string {
  return `${USERS_PATH}/${encodeURIComponent(id)}`;
}

/** The API's codes in words; one it adds later shows as it came. */
export function labelOf(labels: Readonly<Record<string, string>>, code: string): string {
  return labels[code] ?? code;
}

export const REASON_LABELS: Readonly<Record<string, string>> = {
  FRAUD: "Fraud",
  IMPERSONATION: "Pretends to be another business or person",
  PROHIBITED: "Sells something we don't allow",
  UNLAWFUL_CONTENT: "Unlawful content",
  SAFETY: "Danger to people",
  ACCOUNT_COMPROMISED: "Someone else is using the account",
  RESOLVED: "The problem is solved",
  MISTAKE: "It was a mistake",
  OWNER_CONFIRMED: "The owner has shown it is their account",
  OTHER: "Other",
};

const AGAINST = [
  "FRAUD",
  "IMPERSONATION",
  "PROHIBITED",
  "UNLAWFUL_CONTENT",
  "SAFETY",
  "ACCOUNT_COMPROMISED",
  "OTHER",
] as const;
const LIFTING = ["RESOLVED", "MISTAKE", "OTHER"] as const;

export const ACCOUNT_COMPROMISED = "ACCOUNT_COMPROMISED";
export const OWNER_CONFIRMED = "OWNER_CONFIRMED";

/** The API's own rule (ST-122, DEC-109), so staff aren't offered a reason it refuses. */
const OPENS_A_STOLEN_ACCOUNT = [OWNER_CONFIRMED, "MISTAKE"] as const;

export const MIN_PROOFS = 2;

/** What shows whose an account is; a code or a call to its number shows nothing. */
export const PROOF_LABELS = {
  OPERATOR_CONFIRMED:
    "The phone company confirmed in writing that the number is back with its owner",
  KNOWN_CONTACT: "They answered on a contact we had before the lock, other than this number",
  CLAIM_EVIDENCE: "They showed the papers their business was approved on, and the names match",
} as const;

export const STATUS_LABELS: Readonly<Record<string, string>> = {
  ACTIVE: "Active",
  TEMPORARILY_CLOSED: "Temporarily closed",
  PERMANENTLY_CLOSED: "Permanently closed",
  SUSPENDED: "Suspended",
  LOCKED: "Locked",
  VERIFIED: "Verified",
  UNVERIFIED: "Not verified",
  PENDING: "Being verified",
  REVOKED: "Verification taken away",
  DRAFT: "Draft",
  PUBLISHED: "Published",
  HIDDEN: "Hidden by the owner",
  ARCHIVED: "Archived",
  MANAGED: "Managed by its owner",
  UNMANAGED: "Nobody manages it now",
  NEVER_MANAGED: "Never managed",
  CLOSED: "Closed",
  ANONYMISED: "Deleted",
  DELETION_PENDING: "Being deleted",
};

export const ROLE_LABELS: Readonly<Record<string, string>> = {
  OWNER: "Owner",
  BRANCH_MANAGER: "Branch manager",
  CATALOG_EDITOR: "Catalog editor",
};

export const CLAIM_LABELS: Readonly<Record<string, string>> = {
  DRAFT: "Started a claim",
  SUBMITTED: "Claim sent",
  IN_REVIEW: "Claim in review",
  INFO_REQUESTED: "Claim waits for their answer",
  APPROVED: "Claim approved",
  REJECTED: "Claim rejected",
  WITHDRAWN: "Claim withdrawn",
  APPEALED: "Claim appealed",
  REVOKED: "Claim taken away",
  EXPIRED: "Claim expired",
};

/** Whether customers can visit a branch: a claimant without a shop sends a work photo (ST-120). */
export const LOCATION_LABELS: Readonly<Record<string, string>> = {
  STOREFRONT: "shop",
  SERVICE_AREA_ONLY: "no shop, service at the customer's place",
  HYBRID: "shop, and service at the customer's place",
};

export const DIMENSION_LABELS: Readonly<Record<string, string>> = {
  OPERATIONAL: "Open or closed",
  MANAGEMENT: "Who manages it",
  PUBLICATION: "Shown to customers",
  VERIFICATION: "Verification",
};

/** One change's words: its button, what will happen, and what is said once it is done. */
export type ActionCopy = {
  open: string;
  heading: string;
  consequence: string;
  confirm: string;
  done: string;
  reasons: readonly string[];
};

/** Exactly the pairs EnforcementChange allows, so the compiler asks for the words of each. */
type ActionKey = EnforcementChange extends infer Change
  ? Change extends EnforcementChange
    ? `${Change["kind"]}.${Change["action"]}`
    : never
  : never;

const ACTIONS: Readonly<Record<ActionKey, ActionCopy>> = {
  "businesses.suspend": {
    open: "Suspend this business",
    heading: "Suspend this business",
    consequence:
      "Customers stop seeing the business, all its branches and everything it sells. The owner " +
      "can still sign in and read their pages, but can't change anything. They are told to " +
      "contact support, not your reason.",
    confirm: "Suspend",
    done: "The business is suspended. Search and its pages follow within a few minutes.",
    reasons: AGAINST,
  },
  "businesses.reinstate": {
    open: "Lift the suspension",
    heading: "Lift the suspension",
    consequence:
      "The business goes back to how it was before: open, closed or hidden. The owner can make " +
      "changes again.",
    confirm: "Lift the suspension",
    done: "The suspension is lifted. Search and its pages follow within a few minutes.",
    reasons: LIFTING,
  },
  "branches.suspend": {
    open: "Suspend",
    heading: "Suspend this branch",
    consequence:
      "Customers stop seeing this branch and what it sells. The business's other branches stay. " +
      "The owner can't change or delete this branch.",
    confirm: "Suspend",
    done: "The branch is suspended. Search and its pages follow within a few minutes.",
    reasons: AGAINST,
  },
  "branches.reinstate": {
    open: "Lift the suspension",
    heading: "Lift this branch's suspension",
    consequence:
      "The branch is published again, and the owner can change it. Customers see it unless the " +
      "whole business is hidden or suspended.",
    confirm: "Lift the suspension",
    done: "The branch is published again. Search and its pages follow within a few minutes.",
    reasons: LIFTING,
  },
  "users.lock": {
    open: "Lock this account",
    heading: "Lock this account",
    consequence:
      "The person is signed out everywhere and can't sign in. Their businesses stay visible: " +
      "suspend each one that customers shouldn't see.",
    confirm: "Lock",
    done: "The account is locked, and the person is signed out everywhere.",
    reasons: AGAINST,
  },
  "users.unlock": {
    open: "Unlock this account",
    heading: "Unlock this account",
    consequence:
      "The person can sign in again. They must sign in anew on every device. If a claim of " +
      "theirs was approved while they were locked, they now become the owner.",
    confirm: "Unlock",
    done: "The account is unlocked. The person can sign in again.",
    reasons: LIFTING,
  },
};

export function actionCopy(change: EnforcementChange): ActionCopy {
  const copy = ACTIONS[`${change.kind}.${change.action}` as ActionKey];
  return change.action === "unlock" && change.lockReason === ACCOUNT_COMPROMISED
    ? { ...copy, reasons: OPENS_A_STOLEN_ACCOUNT }
    : copy;
}

export const FORM_COPY = {
  reason: "Reason",
  chooseReason: "Choose a reason",
  noReason: "Choose a reason.",
  note: "Note for other staff (required)",
  noteHint: "Say why, for whoever looks at this next. Kept for 3 years: no names or phone numbers.",
  shortNote: "Say why, in at least 10 characters.",
  proofs: "What shows that it is their account? Choose at least two.",
  proofsHint:
    "Whoever holds the number can sign in once you unlock. A thief may hold it now, so a code or " +
    "a call to it proves nothing. Never keep a copy of a document.",
  fewProofs: "Choose at least two. With fewer, the account stays locked.",
  code: "Code from your authenticator app",
  codeHint: "Each change needs a new code. If you just used one, wait for the next.",
  noCode: "Enter the 6 digits your authenticator app shows now.",
  cancel: "Cancel",
  lost: "We don't know if it was saved: no answer came. Press Try again to find out.",
  saving: "Saving…",
} as const;

export const FRAME_COPY = {
  stale: "We couldn't read this page again, so it may show how things were before.",
  reloaded: "This page now shows how things are.",
} as const;

export const BUSINESSES_COPY = {
  title: "Find a business",
  guest: "to find a business.",
  label: "Business name or id",
  hint: "At least 3 characters. For a phone number, a Platform Admin uses Find a person.",
  tooShort: "Type at least 3 characters.",
  phone:
    "Don't type a phone number here: it would stay in our logs. A Platform Admin can " +
    "look it up under Find a person.",
  search: "Search",
  searching: "Searching…",
  none: "No business has a name like that.",
  listLabel: "Businesses found, nearest name first",
} as const;

export const BUSINESS_COPY = {
  title: "Business",
  guest: "to see this business.",
  loading: "Loading the business…",
  back: "Find another business",
  adminOnly: "Only a Platform Admin can suspend a business or a branch.",
  suspendedOn: "Suspended on",
  notShown: "No",
  notShownSuspended: "No, while it is suspended. Its branches are hidden too.",
  noReason: "The reason wasn't recorded.",
  noPeople: "Nobody owns or created it: the listing came from our own data.",
  noBranches: "No branches.",
  noHistory: "No changes recorded.",
  renameWaiting: "A new name waits for a check",
} as const;

export const USERS_COPY = {
  title: "Find a person",
  guest: "to find a person.",
  label: "Mobile number",
  hint: "The whole 10-digit number. Every search is recorded with your name on it.",
  invalid: "Enter a 10-digit Indian mobile number.",
  search: "Search",
  searching: "Searching…",
  none: "No account has that number.",
  found: "Account found",
} as const;

export const USER_COPY = {
  title: "Person",
  guest: "to see this person.",
  loading: "Loading the person…",
  back: "Find another person",
  lockedOn: "Locked on",
  noBusinesses: "No part in any business.",
  ownerMissing: "Approved as owner, but not given the role. Unlocking the account gives it.",
  dataRights:
    "A locked person who asks for their data, or to be deleted, writes through the grievance " +
    "form. The Grievance Officer answers.",
} as const;

/** What each refusal means here, and what staff can do. */
export const REFUSAL_TEXT: Readonly<Record<EnforcementRefusal, string>> = {
  "signed-out": "Sign in to continue.",
  forbidden: "You don't have the role for this. Ask a Platform Admin.",
  "factor-required": "Enter your authenticator code to continue.",
  "consent-required": "Accept the current terms to continue.",
  "conflict-of-interest":
    "You have, or had, a part in this: it is you, another Platform Admin, or a business you " +
    "work on, created or claimed. Another admin must do it.",
  "not-found": "We couldn't find it. Check the link, or search again.",
  changed: "Someone changed this since you opened it. Reload the page to see how it is now.",
  invalid: "Something in the form isn't valid. Check it and try again.",
  "code-invalid": "That code isn't right, or was used already. Enter the next one the app shows.",
  "code-locked":
    "Too many wrong codes. Wait 15 minutes, or ask another admin to make this change now.",
  "code-again": "That confirmation ran out. Enter a new code.",
  "proofs-required":
    "Someone else was using this account. Reload the page, then unlock it with two proofs of its " +
    "owner, or as a mistake.",
  "rate-limited": "That's the most searches you can make in an hour. Try again later.",
  unavailable: "The service isn't answering. Try again in a moment.",
};

export const RETRY_LABELS: Readonly<Partial<Record<EnforcementRefusal, string>>> = {
  unavailable: "Try again",
  changed: "Reload",
  "proofs-required": "Reload",
};
