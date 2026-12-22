"use client";

import {
  createContext,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import type { ConfirmPart } from "./catalog-writes";
import type { OfferName } from "./Titled";

// What the offer editor leaves for the branch's list (ST-053 slice e2; design §41.10 "The notice
// and the way back", D-E2-7, S-91 to S-93, E2-UX6, E2-UX7): one entry in the shell, for one person,
// business and branch, read once and cleared by reading; another person or a sign-out clears it.
// It holds the title and the category for "Add another", never a key, a body, a SKU or a quantity,
// and nothing of it goes to a URL, `history.state` or storage. "Unsaved" lets the shell's menu ask
// before leaving the editor.

export type NoticeScope = { userId: string; businessId: string; branchId: string };

export type SavedOutcome = "draft" | "draftCreator" | "published";

/** A create's notice: its outcome, and the category for "Add another". */
export type CreatedNotice = {
  scope: NoticeScope;
  title: OfferName;
  outcome: SavedOutcome;
  category: { id: string; name: string };
};

/** An edit's notice (e3a, E3-UX15): the status saved, and what the visit confirmed. */
export type EditedNotice = {
  scope: NoticeScope;
  title: OfferName;
  outcome: "edited";
  status: string;
  isPublished: boolean;
  confirmed: readonly ConfirmPart[];
};

export type SavedNotice = CreatedNotice | EditedNotice;

type Start = { scope: NoticeScope; categoryId: string };

export type OfferNoticeStore = {
  putSaved: (notice: SavedNotice) => void;
  /** The list's notice for this scope, once: reading it clears it. */
  takeSaved: (scope: NoticeScope) => SavedNotice | null;
  /** "Add another in {category}": the editor starts in that category. */
  putStart: (scope: NoticeScope, categoryId: string) => void;
  takeStart: (scope: NoticeScope) => string | null;
  /** The category to start in, left in place: what a render may read; an effect takes it. */
  peekStart: (scope: NoticeScope) => string | null;
  isUnsaved: boolean;
  setUnsaved: (isUnsaved: boolean) => void;
};

const isSame = (first: NoticeScope, second: NoticeScope) =>
  first.userId === second.userId &&
  first.businessId === second.businessId &&
  first.branchId === second.branchId;

/** Outside a shell nothing is kept: a page there has no notice to read. */
const NOTHING_KEPT: OfferNoticeStore = {
  putSaved: () => undefined,
  takeSaved: () => null,
  putStart: () => undefined,
  takeStart: () => null,
  peekStart: () => null,
  isUnsaved: false,
  setUnsaved: () => undefined,
};

const OfferNoticeContext = createContext<OfferNoticeStore>(NOTHING_KEPT);

export function useOfferNotice(): OfferNoticeStore {
  return useContext(OfferNoticeContext);
}

/** The shell's store, for `userId`: a change of person, or none, clears it. */
export function OfferNoticeProvider({
  userId,
  children,
}: {
  userId: string | null;
  children: ReactNode;
}) {
  const saved = useRef<SavedNotice | null>(null);
  const start = useRef<Start | null>(null);
  const [isUnsaved, setUnsaved] = useState(false);
  // A change of person clears it; the first mount has nothing to clear, and clearing then would
  // drop what a page put while the shell was still mounting.
  const owner = useRef(userId);
  useEffect(() => {
    if (owner.current === userId) return;
    owner.current = userId;
    saved.current = null;
    start.current = null;
    setUnsaved(false);
  }, [userId]);
  const store = useMemo<OfferNoticeStore>(
    () => ({
      putSaved: (notice) => {
        saved.current = notice.scope.userId === userId ? notice : null;
      },
      takeSaved: (scope) => taken(saved, scope),
      putStart: (scope, categoryId) => {
        start.current = scope.userId === userId ? { scope, categoryId } : null;
      },
      takeStart: (scope) => taken(start, scope)?.categoryId ?? null,
      peekStart: (scope) => {
        const entry = start.current;
        return entry !== null && isSame(entry.scope, scope) ? entry.categoryId : null;
      },
      isUnsaved,
      setUnsaved,
    }),
    [userId, isUnsaved],
  );
  return <OfferNoticeContext.Provider value={store}>{children}</OfferNoticeContext.Provider>;
}

/**
 * The category "Add another" left for this scope, read when the page opens, so the editor mounts
 * once and in it. The render only peeks (it stays pure); the mount effect takes it, so a later page
 * doesn't start there too, and only if it is still the entry read: one put since is another
 * page's, and stays.
 */
export function useStartCategory(scope: NoticeScope): string | null {
  const notices = useOfferNotice();
  const [start] = useState(() => notices.peekStart(scope));
  useEffect(() => {
    // The same category put again for this scope since would start there too: taking it is right.
    if (start !== null && notices.peekStart(scope) === start) notices.takeStart(scope);
    // Once, when the page opens: a later render must not take what another page put.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  return start;
}

/** The entry if it is this scope's; any read clears it, so another branch never sees it later. */
function taken<T extends { scope: NoticeScope }>(
  slot: { current: T | null },
  scope: NoticeScope,
): T | null {
  const entry = slot.current;
  slot.current = null;
  return entry !== null && isSame(entry.scope, scope) ? entry : null;
}
