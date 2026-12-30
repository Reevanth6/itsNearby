import {
  NOT_ALLOWED_CODE,
  PUBLISHED,
  SUSPENDED,
  UNMANAGED_CODE,
  type OfferRefusal,
} from "@/lib/offers-api";
import { isIndefinite } from "../catalog-writes";
import { editFieldOf, groupOfField } from "./edit-fields";
import { CHECK_FIELDS, NO_SUMMARY, type Summary } from "./editor-answers";
import { checkDraft, type Problem } from "./offer-checks";
import { closedReasonOf, type OfferDraft, type OfferKind } from "./offer-draft";
import { changedGroupsOf, type EditBase } from "./offer-edit";
import { FALLBACK_REFUSAL, refusalOf, type Refusal } from "./offer-errors";

// What the edit page does with a refused write (ST-053 slice e3a; design §43.11 items 3, 11, 13
// and 14; D-E3, D-E3-2, D-E3-6, S-105): a 412 or no answer reads the offer again and rebases; a
// lock found during an edit reads it again and locks; a field's problem is drawn at its field.

export type EditRefusal =
  /** 412: someone else saved; re-read and rebase. */
  | { kind: "conflict" }
  /** No answer: it may have landed; re-read and rebase. */
  | { kind: "lost" }
  | { kind: "signed-out" }
  | { kind: "not-found" }
  /** SUSPENDED, unmanaged or the category closed since it was read: re-read and lock (S-105). */
  | { kind: "locked"; reason: "category" | "unmanaged" | "not-allowed" }
  | { kind: "summary"; summary: Summary };

const TRY_LATER: Refusal = { key: "wp.common.tryLater", field: null };

const CATEGORY_CODES = new Set([
  "category_directory_only",
  "category_restricted",
  "category_not_available",
]);

export function editRefusalOf(refusal: OfferRefusal): EditRefusal {
  // A 429 never ran: nothing landed, so there is nothing to read again.
  if (refusal.status === "rate-limited") return summaryOf(TRY_LATER);
  if (isIndefinite(refusal)) return { kind: "lost" };
  switch (refusal.status) {
    case "conflict":
      return { kind: "conflict" };
    case "signed-out":
    case "not-found":
      return { kind: refusal.status };
    case "invalid":
      return refusal.fields.length === 0
        ? summaryOf(FALLBACK_REFUSAL)
        : {
            kind: "summary",
            summary: {
              ...NO_SUMMARY,
              problems: refusal.fields.map(({ field, code }) => ({
                field: editFieldOf(field),
                code,
              })),
            },
          };
    case "refused":
      if (refusal.code === UNMANAGED_CODE) return { kind: "locked", reason: "unmanaged" };
      // Its state, or its business's: suspended since it was read (ST-081).
      if (refusal.code === NOT_ALLOWED_CODE) return { kind: "locked", reason: "not-allowed" };
      if (CATEGORY_CODES.has(refusal.code)) return { kind: "locked", reason: "category" };
      return summaryOf(refusalOf(refusal.code));
    default:
      // A 413, or a blocked publish where none was asked: one plain sentence.
      return summaryOf(refusal.status === "too-large" ? refusalOf("too_large") : FALLBACK_REFUSAL);
  }
}

function summaryOf(refusal: Refusal): EditRefusal {
  return { kind: "summary", summary: { ...NO_SUMMARY, refusals: [refusal] } };
}

/** A publish blocked by its checks (D-E12): each check at the field that fixes it (AC-e10). */
export function blockedSummaryOf(fields: readonly Problem[]): Summary {
  return {
    problems: fields.map(({ field, code }) => ({ field: CHECK_FIELDS.get(code) ?? field, code })),
    refusals: [],
    isPublishBlocked: true,
  };
}

/** Why the offer can't be changed here, or null (D-E6, D-E8, S-105, E3-UX5). */
export type ReadOnly = "suspended" | "category" | null;

/**
 * SUSPENDED, or a category that is gone (its placeholder takes nothing), closed, or of another
 * kind. No right to write is the page's to say; a category not read yet locks, it isn't this.
 */
export function readOnlyOf(model: { base: EditBase }): ReadOnly {
  const { offer, category } = model.base;
  if (offer.status === SUSPENDED) return "suspended";
  const isOtherKind = category.kind !== "MIXED" && category.kind !== offer.kind;
  const isClosed = isOtherKind || closedReasonOf(category, offer.kind as OfferKind) !== null;
  return isClosed ? "category" : null;
}

export type EditCheckContext = {
  base: EditBase;
  draft: OfferDraft;
  isPublish: boolean;
  firstDay: string;
  lastDay: string;
};

/**
 * D-E3-2: the page's checks on the groups a Save sends only, so an ended offer's SKU fix isn't
 * refused for its past date. A published offer in a stock-tracked category needs a stock status
 * whatever is sent, as publishing does (`OfferService`).
 */
export function editProblemsOf(context: EditCheckContext): Problem[] {
  const { base, draft } = context;
  const groups = changedGroupsOf(base, draft);
  const problems = checkDraft(draft, {
    category: base.category,
    isPublish: context.isPublish || base.offer.status === PUBLISHED,
    isEdit: true,
    firstDay: context.firstDay,
    lastDay: context.lastDay,
  });
  return problems.filter((problem) => {
    const group = groupOfField(problem.field);
    return problem.code === "stock_missing" || (group !== null && groups.includes(group));
  });
}

/** The fields the page's own check refused at the last Save, as they stand now. */
export type PageRefusal = { fields: ReadonlySet<string>; isPublish: boolean };

/**
 * What the summary shows: the page's own problems while any of the fields it refused still has one,
 * else the API's last answer (E-UX7, AC-e10).
 */
export function shownProblemsOf(
  refused: PageRefusal | undefined,
  model: { base: EditBase; draft: OfferDraft } | null,
  window: { firstDay: string; lastDay: string },
  summary: Summary,
): Summary {
  const problems =
    refused === undefined || model === null
      ? []
      : editProblemsOf({ ...model, isPublish: refused.isPublish, ...window }).filter((problem) =>
          refused.fields.has(problem.field),
        );
  if (problems.length === 0) return summary;
  return { problems, refusals: [], isPublishBlocked: false };
}
