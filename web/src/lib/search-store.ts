import type { Locale } from "@/lib/i18n";
import { roundedPoint, type Point } from "@/lib/location";
import type { ResultCard, SearchPage } from "@/lib/search-answer";

// What the tab keeps of its searches (SRCH-06, DEC-026), so that Back shows the same cards at the
// same place: the loaded pages in this module's memory, and how far the visitor was in
// sessionStorage. Written only from effects and event handlers: this module also loads on the
// Next.js server, where anything written during a render would be shared between visitors (CS-43).

/** A cursor lives 30 minutes (07 SR-5): an older search can't load its next page. */
export const SEARCH_KEPT_MS = 30 * 60 * 1_000;

/** The searches kept, in memory and in sessionStorage: the newest. */
export const MAX_KEPT_SEARCHES = 5;

const PROGRESS_KEY = "itsnearby.searchProgress";
const PROGRESS_VERSION = 1;

/** A search's loaded pages: the first page's header, and every card so far. */
export type StoredSearch = Omit<SearchPage, "cards" | "nextCursor"> & {
  cards: readonly ResultCard[];
  nextCursor: string | null;
  /** When its latest page was answered (ms): that page's cursor lives 30 minutes from here. */
  answeredAt: number;
  /** A guest's list taken over at sign-in, whose next page is still to be asked for (SRCH-X4). */
  isContinuing: boolean;
};

/** How far the visitor was in a search, kept across a reload. */
export type SearchProgress = { cardCount: number; scrollY: number };

export type SearchKeyParts = {
  locale: Locale;
  /** The canonical URL query (`writeSearchState`). */
  query: string;
  /** The point sent to the API; null when none was. */
  origin: Point | null;
  /** The signed-in user's id; null for a guest. */
  userId: string | null;
};

// Newest last: a Map keeps insertion order, so `showAsNewest` deletes a key before it sets it.
const searches = new Map<string, StoredSearch>();
let awaitingSignIn: string | null = null;

/**
 * One key per search and asker. The locale, because names come in the answer's language; the
 * user's id, because another tab can replace one user with another with no guest state between,
 * and a guest's and a user's lists end at different depths (SRCH-X4).
 */
export function searchKeyOf({ locale, query, origin, userId }: SearchKeyParts): string {
  const rounded = origin === null ? null : roundedPoint(origin);
  const point = rounded === null ? "" : `${rounded.lat},${rounded.lon}`;
  return JSON.stringify([locale, query, point, userId ?? "guest"]);
}

/**
 * The key of a search's progress in sessionStorage. Without the origin sent, so nothing derived
 * from an approximate area is stored (LOC-01.7), and without the user's id.
 */
export function progressKeyOf({ locale, query, userId }: Omit<SearchKeyParts, "origin">): string {
  return JSON.stringify([locale, query, userId === null ? "guest" : "user"]);
}

/**
 * The search as kept, or null when it isn't kept or its 30 minutes are over. A search read here is
 * being shown, so it becomes the newest: the one evicted is the one shown longest ago. It changes
 * the store, so, like every write, it is called from effects and event handlers only.
 */
export function storedSearch(key: string, now: number): StoredSearch | null {
  const kept = searches.get(key);
  if (kept === undefined) return null;
  // An entry "from the future" (the clock was set back) can't be trusted to be young either.
  if (now >= kept.answeredAt && now - kept.answeredAt < SEARCH_KEPT_MS) {
    return showAsNewest(key, kept);
  }
  searches.delete(key);
  return null;
}

/** Keeps a search's first page as the newest; the one shown longest ago goes when 5 are kept. */
export function keepSearch(key: string, page: SearchPage, now: number): StoredSearch {
  const { cards, nextCursor, ...header } = page;
  const kept = showAsNewest(key, {
    ...header,
    cards: withoutRepeats([], cards),
    nextCursor,
    answeredAt: now,
    isContinuing: false,
  });
  for (const oldest of searches.keys()) {
    if (searches.size <= MAX_KEPT_SEARCHES) break;
    searches.delete(oldest);
  }
  return kept;
}

function showAsNewest(key: string, search: StoredSearch): StoredSearch {
  searches.delete(key);
  searches.set(key, search);
  return search;
}

/**
 * Adds the page that `cursor` asked for, or returns null when the search no longer expects it
 * (another request already added it, or the search was replaced). A document can move across the
 * cursor between two pages (07 SR-5), so a card already listed is dropped; a page that adds
 * nothing new still moves the cursor on. The page's cursor is new, so the 30 minutes start again.
 */
export function appendPage(
  key: string,
  cursor: string,
  page: SearchPage,
  now: number,
): StoredSearch | null {
  const kept = searches.get(key);
  if (kept === undefined || kept.nextCursor !== cursor) return null;
  return showAsNewest(key, {
    ...kept,
    cards: withoutRepeats(kept.cards, page.cards),
    nextCursor: page.nextCursor,
    answeredAt: now,
    isContinuing: false,
  });
}

/** Nothing of this search is kept any more: neither its pages nor the visitor's place in it. */
export function dropSearch({ key, progressKey }: { key: string; progressKey: string }): void {
  searches.delete(key);
  writeProgressItems(readProgressItems().filter((kept) => kept.key !== progressKey));
}

/** Sign-out or another user: nothing of the previous asker's searches stays in the tab. */
export function clearSearches(): void {
  searches.clear();
  awaitingSignIn = null;
  writeProgressItems([]);
}

/**
 * A guest's search waits for sign-in at 200 results (SRCH-X4). Back as a user, `resumeAfterSignIn`
 * hands its pages to the user's key, so the list continues (SCR-MC-05); the cursor isn't bound to
 * the caller.
 */
export function awaitSignIn(guestKey: string): void {
  awaitingSignIn = guestKey;
}

/**
 * Hands the waiting guest's pages of this same search, and their place in it, to the user; true
 * when it did. Not for another search (signing in there never takes over the waiting one's cards),
 * an expired one, or a guest who came back without signing in: their search goes on waiting.
 */
export function resumeAfterSignIn(search: SearchKeyParts, now: number): boolean {
  const asGuest = { ...search, userId: null };
  const guestKey = searchKeyOf(asGuest);
  if (search.userId === null || awaitingSignIn !== guestKey) return false;
  awaitingSignIn = null;
  const waiting = storedSearch(guestKey, now);
  if (waiting === null) return false;
  const progress = searchProgress(progressKeyOf(asGuest));
  dropSearch({ key: guestKey, progressKey: progressKeyOf(asGuest) });
  showAsNewest(searchKeyOf(search), { ...waiting, isContinuing: true });
  if (progress !== null) keepSearchProgress(progressKeyOf(search), progress);
  return true;
}

/** How far the visitor was in this search, or null when unknown or unreadable. */
export function searchProgress(progressKey: string): SearchProgress | null {
  const item = readProgressItems().find((kept) => kept.key === progressKey);
  return item === undefined ? null : { cardCount: item.cardCount, scrollY: item.scrollY };
}

export function keepSearchProgress(progressKey: string, progress: SearchProgress): void {
  const others = readProgressItems().filter((kept) => kept.key !== progressKey);
  // Safari reports a negative scrollY while the page is pulled past its top.
  const item = { key: progressKey, ...progress, scrollY: Math.max(0, progress.scrollY) };
  writeProgressItems([item, ...others].slice(0, MAX_KEPT_SEARCHES));
}

function withoutRepeats(
  listed: readonly ResultCard[],
  added: readonly ResultCard[],
): readonly ResultCard[] {
  const seen = new Set(listed.map((card) => card.key));
  const fresh = added.filter((card) => {
    if (seen.has(card.key)) return false;
    seen.add(card.key);
    return true;
  });
  return [...listed, ...fresh];
}

type ProgressItem = SearchProgress & { key: string };

/**
 * What sessionStorage holds, newest first. Anything else there (another version, not JSON, other
 * types, storage blocked) is ignored: the list then starts at the top.
 */
function readProgressItems(): ProgressItem[] {
  try {
    const kept = JSON.parse(sessionStorage.getItem(PROGRESS_KEY) ?? "null") as {
      version?: unknown;
      items?: unknown;
    } | null;
    if (kept?.version !== PROGRESS_VERSION || !Array.isArray(kept.items)) return [];
    return kept.items.filter(isProgressItem);
  } catch {
    return [];
  }
}

function writeProgressItems(items: ProgressItem[]): void {
  try {
    sessionStorage.setItem(PROGRESS_KEY, JSON.stringify({ version: PROGRESS_VERSION, items }));
  } catch (error) {
    console.warn("The place in the search results could not be kept", error);
  }
}

function isProgressItem(value: unknown): value is ProgressItem {
  const item = value as Record<string, unknown> | null;
  return (
    typeof item?.key === "string" &&
    Number.isInteger(item.cardCount) &&
    (item.cardCount as number) >= 0 &&
    Number.isFinite(item.scrollY) &&
    (item.scrollY as number) >= 0
  );
}
