import { getWithSession, getSession, sendWithSession } from "@/lib/auth";

// Recent searches (ENG-02, DEC-020, SCR-MC-03/04). A guest's stay on this device, in versioned
// localStorage (ARC-07.2); a signed-in user's are on the server (API-30.7), which records them when
// they search. Merging a guest's into the account on sign-in comes with ST-072 (ENG-02.1).

/** How many a guest keeps on the device (provisional; the server keeps 50 per account). */
export const MAX_GUEST_RECENT_SEARCHES = 20;

/** How many the home and the empty search input show (SCR-MC-03/04). */
export const RECENT_SEARCHES_SHOWN = 5;

const STORAGE_KEY = "itsnearby.recentSearches";
const STORAGE_VERSION = 1;

export type RecentSearch = { text: string; searchedAt: string };

/** A guest's recent searches, newest first; none when storage is blocked or holds something else. */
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
  const others = guestRecentSearches().filter(
    (recent) => recent.text.toLocaleLowerCase() !== searched.toLocaleLowerCase(),
  );
  const items = [{ text: searched, searchedAt: now.toISOString() }, ...others].slice(
    0,
    MAX_GUEST_RECENT_SEARCHES,
  );
  write(JSON.stringify({ version: STORAGE_VERSION, items }));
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
 * when the server can't be reached: recents are a convenience, never an error (SCR-MC-04).
 */
export async function recentSearches(): Promise<RecentSearch[]> {
  if (getSession().status !== "signed-in") return guestRecentSearches();
  try {
    const response = await getWithSession("/v1/me/search-history");
    const body = (await response.json()) as { items?: { queryText: string; searchedAt: string }[] };
    return (body.items ?? []).map((item) => ({
      text: item.queryText,
      searchedAt: item.searchedAt,
    }));
  } catch {
    return [];
  }
}

/** Clears the account's history when signed in (API-30.7 DELETE), else this device's. */
export async function clearRecentSearches(): Promise<void> {
  if (getSession().status !== "signed-in") {
    clearGuestRecentSearches();
    return;
  }
  await sendWithSession("/v1/me/search-history", "DELETE");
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

function write(value: string): void {
  try {
    localStorage.setItem(STORAGE_KEY, value);
  } catch (error) {
    console.warn("Recent searches could not be kept on this device", error);
  }
}
