import { ApiError, getWithSession, sendWithSession } from "@/lib/auth";
import {
  branchRefusalOf,
  type BranchOutcome,
  type BranchRefusal,
  type ReviewPage,
} from "@/lib/branch-review-api";
import { reportUnreadable } from "@/lib/faults/unreadable";

// The staff review of verified businesses' renames (ST-053 slice b0b; design §21.3, §22.2, §24;
// DEC-055, DEC-056). The API enforces the staff roles, the staff factor and every rule; these
// calls only say what an answer means.

const RENAMES_PATH = "/v1/admin/business-renames";
const RENAME_DROPPED = "rename_dropped";

export type RenameNames = { displayName: string; displayNameKn: string | null };

/** DEC-056: the names before the last approved rename, staff only. */
export type PreviousNames = RenameNames & { replacedAt: string };

/** One waiting rename: public facts only, never who asked or the legal name (security §22.2). */
export type RenameItem = {
  businessId: string;
  current: RenameNames;
  pending: RenameNames;
  /** The decision's fencing token: sent back as read. */
  requestedAt: string;
  verificationStatus: string;
  branchCount: number;
  categories: string[];
  localities: string[];
  previous: PreviousNames | null;
};

/** A staff decision (§21.3): the staff member's own reason code, and a note for the audit. */
export type RenameDecision = { decision: "APPROVE" | "REJECT"; reasonCode: string; note: string };

export type RenameSaved = { businessId: string; version: number };

export function listRenames(cursor: string | null): Promise<BranchOutcome<ReviewPage<RenameItem>>> {
  return attempt(async () => {
    const query = cursor === null ? "" : `?${new URLSearchParams({ cursor })}`;
    const body: unknown = await (await getWithSession(`${RENAMES_PATH}${query}`)).json();
    return shaped(body, isRenamePage);
  });
}

/** One business's waiting rename, as its list item (404 when none waits now). */
export function findRename(businessId: string): Promise<BranchOutcome<RenameItem>> {
  return attempt(async () => {
    const path = `${RENAMES_PATH}/${encodeURIComponent(businessId)}`;
    return shaped(await (await getWithSession(path)).json(), isRenameItem);
  });
}

/**
 * §21.3: naming the request time read, so an owner's new rename or withdrawal in between is
 * refused (409). `idempotencyKey` is one per opened request time: a retry replays the stored
 * answer.
 */
export function decideRename(
  item: RenameItem,
  idempotencyKey: string,
  decision: RenameDecision,
): Promise<BranchOutcome<RenameSaved>> {
  return attempt(async () => {
    const note = decision.note.trim();
    const response = await sendWithSession(
      `${RENAMES_PATH}/${encodeURIComponent(item.businessId)}/decision`,
      "POST",
      {
        decision: decision.decision,
        reasonCode: decision.reasonCode,
        note: note === "" ? null : note,
        requestedAt: item.requestedAt,
      },
      { "Idempotency-Key": idempotencyKey },
    );
    return shaped(await response.json(), isRenameSaved);
  });
}

/**
 * The branch pages' refusals, and 409. `rename_dropped`: the business is no longer verified, so
 * its rename was dropped and nothing waits, as after someone else's decision (design §24). Any
 * other 409: the owner changed or withdrew the rename, and a reload shows what waits now.
 */
export function renameRefusalOf(error: unknown): BranchRefusal {
  if (error instanceof ApiError && error.status === 409) {
    return error.code === RENAME_DROPPED ? "not-found" : "changed";
  }
  return branchRefusalOf(error);
}

async function attempt<T>(call: () => Promise<T>): Promise<BranchOutcome<T>> {
  try {
    return { status: "done", value: await call() };
  } catch (error) {
    return { status: "refused", refusal: renameRefusalOf(error) };
  }
}

/** An answer of another shape is a fault, not a refusal: warned of, shown unavailable (CS-17). */
function shaped<T>(body: unknown, isExpected: (value: unknown) => value is T): T {
  if (isExpected(body)) return body;
  console.warn("Business rename answer could not be read");
  reportUnreadable("admin");
  throw new Error("Unexpected business rename answer");
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isText(value: unknown): value is string {
  return typeof value === "string";
}

function isTexts(value: unknown): value is string[] {
  return Array.isArray(value) && value.every(isText);
}

function isNames(value: unknown): value is RenameNames {
  return (
    isObject(value) &&
    isText(value.displayName) &&
    (value.displayNameKn === null || isText(value.displayNameKn))
  );
}

function isPrevious(value: unknown): boolean {
  return value === null || (isNames(value) && isText((value as PreviousNames).replacedAt));
}

function isRenameItem(value: unknown): value is RenameItem {
  return (
    isObject(value) &&
    isText(value.businessId) &&
    isNames(value.current) &&
    isNames(value.pending) &&
    isText(value.requestedAt) &&
    isText(value.verificationStatus) &&
    typeof value.branchCount === "number" &&
    isTexts(value.categories) &&
    isTexts(value.localities) &&
    isPrevious(value.previous)
  );
}

function isRenamePage(value: unknown): value is ReviewPage<RenameItem> {
  return (
    isObject(value) &&
    Array.isArray(value.items) &&
    value.items.every(isRenameItem) &&
    (value.nextCursor === null || isText(value.nextCursor))
  );
}

function isRenameSaved(value: unknown): value is RenameSaved {
  return isObject(value) && isText(value.businessId) && typeof value.version === "number";
}
