import { ApiError, getWithSession, getSession, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";

// Recent searches (ENG-02, DEC-020, SCR-MC-03/04). A guest's stay on this device, in versioned
// localStorage (ARC-07.2); a signed-in user's are on the server (API-30.7), which records them when
// they search. Merging a guest's into the account on sign-in comes with ST-072 (ENG-02.1).

/** How many a guest keeps on the device (provisional; the server keeps 50 per account). */
export const MAX_GUEST_RECENT_SEARCHES = 20;

/** How many the home and the empty search input show (SCR-MC-03/04). */
export const RECENT_SEARCHES_SHOWN = 5;

const STORAGE_KEY = "itsnearby.recentSearches";
const STORAGE_VERSION = 1;
const HISTORY_PATH = "/v1/me/search-history";

export type RecentSearch = {
  text: string;
  searchedAt: string;
  /** The account's entry; a guest's has none, as the device keeps one per text. */
  id?: string;
};

/** An item of API-30.7's answer, as far as the recents read it. */
type HistoryItem = { id: string; queryText: string; searchedAt: string };

/** A guest's recent searches, newest first; none when storage is blocked or holds anything else. */
export function guestRecentSearches(): RecentSearch[] {
  let kept: string | null;
  try {
    kept = localStorage.getItem(STORAGE_KEY);
  } catch {
    return [];
  }
  if (kept === null) return [];
  try {
    const parsed = JSON.parse(kept) as { version?: unknown; items?: unknown };
    if (parsed.version !== STORAGE_VERSION || !Array.isArray(parsed.items)) return [];
    return parsed.items.filter(isRecentSearch).slice(0, MAX_GUEST_RECENT_SEARCHES);
  } catch {
    return [];
  }
}

/**
 * Keeps a guest's search on the device: newest first, once per text whatever its case, spaces
 * collapsed as the server does.
 */
export function rememberGuestSearch(text: string, now: Date = new Date()): void {
  const searched = singleSpaced(text);
  if (searched === "") return;
  keep([{ text: searched, searchedAt: now.toISOString() }, ...guestSearchesBut(searched)]);
}

export function clearGuestRecentSearches(): void {
  try {
    localStorage.removeItem(STORAGE_KEY);
  } catch {
    // Storage is blocked: there is nothing kept to clear.
  }
}

/**
 * The recent searches to show: the account's when signed in (API-30.7), else this device's. Empty
 * when the server can't be reached or its answer can't be read: recents are a convenience, never an
 * error (SCR-MC-04).
 */
export async function recentSearches(): Promise<RecentSearch[]> {
  if (getSession().status !== "signed-in") return guestRecentSearches();
  let body: unknown;
  try {
    body = await (await getWithSession(HISTORY_PATH)).json();
  } catch {
    // Unreachable or failing: the account's show again next time.
    return [];
  }
  if (!isHistory(body)) {
    // So a changed API shows up. Not the answer itself: it is the user's searches.
    console.warn("Search history answer could not be read");
    reportUnreadable("search");
    return [];
  }
  return body.items.map(({ id, queryText, searchedAt }) => ({ id, text: queryText, searchedAt }));
}

/** Clears the account's history when signed in (API-30.7 DELETE), else this device's. */
export async function clearRecentSearches(): Promise<void> {
  if (getSession().status !== "signed-in") {
    clearGuestRecentSearches();
    return;
  }
  await sendWithSession(HISTORY_PATH, "DELETE");
}

/**
 * Removes one (SCR-MC-03): the account's entry (API-30.7 DELETE), else this device's. An entry the
 * account no longer has was removed elsewhere, which is what was asked for.
 */
export async function removeRecentSearch({ id, text }: RecentSearch): Promise<void> {
  if (id === undefined) return keep(guestSearchesBut(text));
  try {
    await sendWithSession(`${HISTORY_PATH}/${id}`, "DELETE");
  } catch (error) {
    if (!(error instanceof ApiError && error.status === 404)) throw error;
  }
}

/** This device's, read again, without this text whatever its case. */
function guestSearchesBut(text: string): RecentSearch[] {
  const folded = text.toLocaleLowerCase();
  return guestRecentSearches().filter((recent) => recent.text.toLocaleLowerCase() !== folded);
}

export function singleSpaced(text: string): string {
  return text.trim().split(/\s+/u).join(" ");
}

function isRecentSearch(value: unknown): value is RecentSearch {
  const item = value as Partial<RecentSearch> | null;
  return (
    typeof item === "object" &&
    item !== null &&
    typeof item.text === "string" &&
    item.text.trim() !== "" &&
    typeof item.searchedAt === "string"
  );
}

function isHistory(value: unknown): value is { items: HistoryItem[] } {
  const body = value as { items?: unknown } | null;
  return (
    typeof body === "object" &&
    body !== null &&
    Array.isArray(body.items) &&
    body.items.every(isHistoryItem)
  );
}

function isHistoryItem(value: unknown): value is HistoryItem {
  const item = value as Partial<HistoryItem> | null;
  return (
    typeof item === "object" &&
    item !== null &&
    typeof item.id === "string" &&
    typeof item.queryText === "string" &&
    typeof item.searchedAt === "string"
  );
}

function keep(searches: readonly RecentSearch[]): void {
  const items = searches.slice(0, MAX_GUEST_RECENT_SEARCHES);
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ version: STORAGE_VERSION, items }));
  } catch (error) {
    console.warn("Recent searches could not be kept on this device", error);
  }
}
