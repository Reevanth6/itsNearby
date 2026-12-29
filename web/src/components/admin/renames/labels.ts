import { confirming, SHARED_REFUSALS, type ReviewCopy } from "@/components/admin/reviews/copy";

// Console copy for the staff review of renames (ST-053 slice b0b; design §21.3, §21.4, §24).
// English-first in R0, as the rest of the console. TODO(R0, ST-053): through t().

export const RENAMES_PATH = "/admin/business-renames";

export const RENAME_COPY = {
  listPath: RENAMES_PATH,
  title: "Names to check",
  intro:
    "New names of verified businesses, oldest request first. Customers see the current name " +
    "until you decide.",
  guest: "to check new names.",
  caption: "New names waiting for a check, oldest first",
  columns: ["New name", "Current name", "Asked on", "Branches"],
  loading: "Loading new names…",
  empty: "No new names to check.",
  itemTitle: "Name to check",
  loadingItem: "Loading the name…",
  current: "Customers see now",
  pending: "The owner asked for",
  kannada: "Kannada",
  noKannada: "No Kannada name",
  previous: "Name before the last approved rename",
  replacedAt: "Replaced on",
  impersonation:
    "If the new name copies another business, reject it as " +
    '"Looks like another business\'s name". ' +
    "A Platform Admin can suspend the business while it is checked again.",
  approve: "Approve the new name",
  reject: "Keep the current name",
  reasons: {
    APPROVE: {
      MATCHES_BUSINESS: "The new name matches the business",
      MINOR_CHANGE: "A small change (spelling, spacing, a word added)",
    },
    REJECT: {
      MISLEADING: "Misleading",
      IMPERSONATION: "Looks like another business's name",
      CONTACT_OR_PROMOTION: "Has contact details or promotion",
      OTHER: "Other",
    },
  },
  confirmApprove: confirming(
    "Customers will see the new name straight away, and search will update.",
  ),
  confirmReject: confirming(
    "The new name will be dropped and customers keep seeing the current one.",
  ),
  doneApprove: "The new name is now shown.",
  doneReject: "The current name stays.",
  back: "Back to names to check",
  /** What each refusal means on a rename page, and what staff can do. */
  refusals: {
    ...SHARED_REFUSALS,
    "conflict-of-interest":
      "You hold a role on this business, claim it, or asked for this name, so another staff " +
      "member must decide.",
    "not-found":
      "This business has no new name waiting. Someone may have decided it, the owner withdrew " +
      "it, or the business is no longer verified, so its new name was dropped.",
    changed:
      "The owner changed or withdrew this name since you opened it. Reload it to see what waits " +
      "now.",
  },
  retryLabels: { unavailable: "Try again", changed: "Reload the name" },
} as const satisfies ReviewCopy & Record<string, unknown>;
