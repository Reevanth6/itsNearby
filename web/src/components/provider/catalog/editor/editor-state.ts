import type { OfferCategory } from "@/lib/offer-category";
import {
  EMPTY_DRAFT,
  kindOf,
  withCategory,
  type ClearedPart,
  type OfferDraft,
} from "./offer-draft";

// The editor's draft and the category it is shaped to (ST-053 slice e2; design §41.10 "Changing
// the category", D-E2-6, E2-UX2): a reducer, so a category's answer is applied to the draft as it
// is when the answer comes. The same category read again (another language) only renames; another
// one clears what it doesn't take, says so, and remembers the draft as it was for the old one.

export type EditorState = {
  draft: OfferDraft;
  /** The category the draft is shaped to, as last read (null: none yet). */
  category: OfferCategory | null;
  /** The draft as it was when each category was left, by its id. */
  remembered: ReadonlyMap<string, OfferDraft>;
  /** What the last change of category cleared, for its one status line. */
  cleared: { categoryName: string; parts: readonly ClearedPart[]; detailsCount: number } | null;
};

export type EditorAction =
  { type: "change"; change: Partial<OfferDraft> } | { type: "category"; category: OfferCategory };

export const EMPTY_EDITOR: EditorState = {
  draft: EMPTY_DRAFT,
  category: null,
  remembered: new Map(),
  cleared: null,
};

export function editorReducer(state: EditorState, action: EditorAction): EditorState {
  if (action.type === "change")
    return { ...state, draft: { ...state.draft, ...action.change }, cleared: null };
  const next = action.category;
  const previous = state.category;
  if (previous !== null && previous.id === next.id) return { ...state, category: next };
  const previousKind = previous === null ? null : kindOf(previous, state.draft);
  const change = withCategory(state.draft, previousKind, next, state.remembered.get(next.id));
  const remembered =
    previous === null ? state.remembered : new Map(state.remembered).set(previous.id, state.draft);
  return {
    draft: change.draft,
    category: next,
    remembered,
    cleared:
      change.cleared.length === 0
        ? null
        : { categoryName: next.name, parts: change.cleared, detailsCount: change.detailsCleared },
  };
}
