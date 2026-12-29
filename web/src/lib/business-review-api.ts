import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import {
  branchRefusalOf,
  type BranchOutcome,
  type BranchRefusal,
  type ReviewPage,
} from "@/lib/branch-review-api";
import { reportUnreadable } from "@/lib/faults/unreadable";
import { isNumber, isObject, isText, isTextOrNull } from "@/lib/shape";

// What the staff reviews of a verified business's new name (ST-053 slice b0b) and of its website
// (ST-121) share: a list, one item of it, and a decision that names what was read. The API enforces
// the staff roles, the staff factor and every rule; these calls only say what an answer means.

/** What both items hold: public facts of the business, never who asked (security ST-053 §22.2). */
export type WaitingItem = {
  businessId: string;
  /** Part of the decision's fence: sent back as read. */
  requestedAt: string;
  verificationStatus: string;
  branchCount: number;
  categories: string[];
  localities: string[];
};

/** A staff decision: the staff member's own reason code, and a note for the audit. */
export type ReviewDecision = { decision: "APPROVE" | "REJECT"; reasonCode: string; note: string };

export type ReviewSaved = { businessId: string; version: number };

export type BusinessReview<T extends WaitingItem> = {
  list: (cursor: string | null) => Promise<BranchOutcome<ReviewPage<T>>>;
  /** One business's item, as the list has it (404 when nothing waits now). */
  find: (businessId: string) => Promise<BranchOutcome<T>>;
  /** `idempotencyKey` is one for each opened item: a retry replays the stored answer. */
  decide: (
    item: T,
    idempotencyKey: string,
    decision: ReviewDecision,
  ) => Promise<BranchOutcome<ReviewSaved>>;
};

type Parts<T extends WaitingItem> = {
  path: string;
  /** Names the review in a warning, e.g. "Business rename". */
  name: string;
  isItem: (value: unknown) => value is T;
  /** What the decision sends back besides the request time. */
  fenceOf?: (item: T) => Record<string, unknown>;
  /** A 409's code that doesn't mean "changed since you read it". */
  conflictRefusals?: Readonly<Partial<Record<string, BranchRefusal>>>;
};

/** How the answers of one review are read: `name` names it in a warning. */
export function reviewAnswers(
  name: string,
  conflictRefusals?: Readonly<Partial<Record<string, BranchRefusal>>>,
) {
  return {
    /** An answer of another shape is a fault, not a refusal: warned of, and unavailable (CS-17). */
    shaped<V>(body: unknown, isExpected: (value: unknown) => value is V): V {
      if (isExpected(body)) return body;
      console.warn(`${name} answer could not be read`);
      reportUnreadable("admin");
      throw new Error(`Unexpected ${name.toLowerCase()} answer`);
    },
    async attempt<V>(call: () => Promise<V>): Promise<BranchOutcome<V>> {
      try {
        return { status: "done", value: await call() };
      } catch (error) {
        return { status: "refused", refusal: reviewRefusalOf(error, conflictRefusals) };
      }
    },
  };
}

export function businessReview<T extends WaitingItem>(parts: Parts<T>): BusinessReview<T> {
  const { path, isItem, fenceOf } = parts;
  const { shaped, attempt } = reviewAnswers(parts.name, parts.conflictRefusals);
  const itemPath = (businessId: string) => `${path}/${encodeURIComponent(businessId)}`;
  return {
    list: (cursor) =>
      attempt(async () => {
        const query = cursor === null ? "" : `?${new URLSearchParams({ cursor })}`;
        const body: unknown = await (await getWithSession(`${path}${query}`)).json();
        return shaped(body, (value) => isPageOf(value, isItem));
      }),
    find: (businessId) =>
      attempt(async () =>
        shaped(await (await getWithSession(itemPath(businessId))).json(), isItem),
      ),
    decide: (item, idempotencyKey, decision) =>
      attempt(async () => {
        const note = decision.note.trim();
        const response = await sendWithSession(
          `${itemPath(item.businessId)}/decision`,
          "POST",
          {
            decision: decision.decision,
            reasonCode: decision.reasonCode,
            note: note === "" ? null : note,
            requestedAt: item.requestedAt,
            ...fenceOf?.(item),
          },
          { "Idempotency-Key": idempotencyKey },
        );
        return shaped(await response.json(), isReviewSaved);
      }),
  };
}

/** The branch pages' refusals, and 409: the owner changed what waited, so a reload shows it. */
export function reviewRefusalOf(
  error: unknown,
  conflicts: Readonly<Partial<Record<string, BranchRefusal>>> = {},
): BranchRefusal {
  if (error instanceof ApiError && error.status === 409) return conflicts[error.code] ?? "changed";
  return branchRefusalOf(error);
}

const isTexts = (value: unknown): value is string[] => Array.isArray(value) && value.every(isText);

export function isWaitingItem(value: unknown): value is WaitingItem & Record<string, unknown> {
  return (
    isObject(value) &&
    isText(value.businessId) &&
    isText(value.requestedAt) &&
    isText(value.verificationStatus) &&
    isNumber(value.branchCount) &&
    isTexts(value.categories) &&
    isTexts(value.localities)
  );
}

function isPageOf<T>(value: unknown, isItem: (item: unknown) => item is T): value is ReviewPage<T> {
  return (
    isObject(value) &&
    Array.isArray(value.items) &&
    value.items.every(isItem) &&
    isTextOrNull(value.nextCursor)
  );
}

export function isReviewSaved(value: unknown): value is ReviewSaved {
  return isObject(value) && isText(value.businessId) && isNumber(value.version);
}
