import {
  businessReview,
  isWaitingItem,
  type ReviewDecision,
  type ReviewSaved,
  type WaitingItem,
} from "@/lib/business-review-api";
import { isObject, isText, isTextOrNull } from "@/lib/shape";

// The staff review of verified businesses' renames (ST-053 slice b0b; design §21.3, §22.2, §24;
// DEC-055, DEC-056).

export type RenameNames = { displayName: string; displayNameKn: string | null };

/** DEC-056: the names before the last approved rename, staff only. */
export type PreviousNames = RenameNames & { replacedAt: string };

/** One waiting rename: public facts only, never who asked or the legal name (security §22.2). */
export type RenameItem = WaitingItem & {
  current: RenameNames;
  pending: RenameNames;
  previous: PreviousNames | null;
};

export type RenameDecision = ReviewDecision;
export type RenameSaved = ReviewSaved;

/**
 * `rename_dropped`: the business is no longer verified, so its rename was dropped and nothing
 * waits, as after someone else's decision (design §24).
 */
export const RENAME_CONFLICTS = { rename_dropped: "not-found" } as const;

export const {
  list: listRenames,
  find: findRename,
  decide: decideRename,
} = businessReview<RenameItem>({
  path: "/v1/admin/business-renames",
  name: "Business rename",
  isItem: isRenameItem,
  conflictRefusals: RENAME_CONFLICTS,
});

function isNames(value: unknown): value is RenameNames {
  return isObject(value) && isText(value.displayName) && isTextOrNull(value.displayNameKn);
}

function isPrevious(value: unknown): boolean {
  return value === null || (isNames(value) && isText((value as PreviousNames).replacedAt));
}

function isRenameItem(value: unknown): value is RenameItem {
  return (
    isWaitingItem(value) &&
    isNames(value.current) &&
    isNames(value.pending) &&
    isPrevious(value.previous)
  );
}
