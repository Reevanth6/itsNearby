import type { BranchRefusal } from "@/lib/branch-review-api";
import type { ReviewDecision } from "@/lib/business-review-api";

// What each staff review of a business says for itself (ST-053 slice b0b, ST-121); the words that
// both use are here. English-first in R0, as the rest of the console.

type Choice = ReviewDecision["decision"];

export type DecisionCopy = {
  /** The choices, named by what they do. */
  approve: string;
  reject: string;
  confirmApprove: string;
  confirmReject: string;
  /** The staff member's own reasons for each choice (the API holds the same lists). */
  reasons: Readonly<Record<Choice, Readonly<Record<string, string>>>>;
};

export type ReviewCopy = DecisionCopy & {
  listPath: string;
  itemTitle: string;
  loadingItem: string;
  /** After "Sign in". */
  guest: string;
  back: string;
  doneApprove: string;
  doneReject: string;
  refusals: Readonly<Record<BranchRefusal, string>>;
  retryLabels: Readonly<Partial<Record<BranchRefusal, string>>>;
};

export const FACTS_COPY = {
  requestedAt: "Asked on",
  requester: "Asked by the owner.",
  categories: "Categories",
  localities: "Shop localities",
  noLocalities: "None shown (no published shop, or service area only)",
  branches: "Branches",
} as const;

/** The sentence under the button once it reads Confirm. */
export function confirming(consequence: string): string {
  return `${consequence} Press Confirm to save.`;
}

/** The refusals that read the same for a name and for a website. */
export const SHARED_REFUSALS = {
  "signed-out": "Sign in to continue.",
  forbidden: "You don't have the role for this. Ask a Platform Admin.",
  "factor-required": "Enter your authenticator code to continue.",
  "consent-required": "Accept the current terms to continue.",
  invalid: "Something in the form isn't valid. Check the decision and the note.",
  unavailable: "The service isn't answering. Try again in a moment.",
} as const;

export function itemPathOf(listPath: string, businessId: string): string {
  return `${listPath}/${encodeURIComponent(businessId)}`;
}
