import { profileActionOf, type ProfileAction } from "@/lib/profile-action";

// Security scan 2026-12-26: `?action=call` in a profile's address ran the call for any signed-in
// visitor who opened the link, with nothing showing they had chosen it; a link passed around could
// open the dialer and count a call nobody made. So a tap on one of this site's own action links
// leaves a mark in this tab, and the profile runs the action only when it finds the mark.

/** The mark of the action tapped last in this tab; sessionStorage, so it never leaves the tab. */
export const CHOSEN_ACTION_KEY = "itsnearby.chosenAction";

/** Signing in takes a code from a phone; after this long the tap is no longer the reason. */
const MAX_AGE_MS = 30 * 60_000;

const UUIDS = /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/g;

/**
 * The ids a profile's path carries: the same before and after a redirect to its current name. This
 * counts on a profile's path holding no uuid but the branch's and, on an offer's page, the
 * offer's: a route that put another uuid in its path would have to be told apart here.
 */
const idsOf = (pathname: string) => (pathname.toLowerCase().match(UUIDS) ?? []).join("/");

type Mark = { action: ProfileAction; ids: string; at: number };

type Tap = { metaKey: boolean; ctrlKey: boolean; shiftKey: boolean; altKey: boolean };

/** A tap that opens the link here: with a modifier key it opens in another tab or window. */
export const isPlainTap = (tap: Tap) => !(tap.metaKey || tap.ctrlKey || tap.shiftKey || tap.altKey);

/**
 * Leaves the mark for a tap on a link whose address asks for an action; else nothing. Call it for a
 * plain tap only: another tab has its own storage, and the mark would wait here for nothing.
 */
export function rememberChosenAction(href: string): void {
  const url = new URL(href, window.location.origin);
  const action = profileActionOf(url.searchParams.get("action") ?? undefined);
  if (action === null) return;
  const mark: Mark = { action, ids: idsOf(url.pathname), at: Date.now() };
  try {
    sessionStorage.setItem(CHOSEN_ACTION_KEY, JSON.stringify(mark));
  } catch {
    // Storage refused (private modes): the action isn't run on return, and its button is there.
  }
}

/**
 * True when this tab's last tapped action is `action` on the profile at `pathname`, not long ago.
 * The mark is used up either way, so an action runs once.
 */
export function takeChosenAction(pathname: string, action: ProfileAction): boolean {
  try {
    const stored = sessionStorage.getItem(CHOSEN_ACTION_KEY);
    if (stored === null) return false;
    sessionStorage.removeItem(CHOSEN_ACTION_KEY);
    const mark = JSON.parse(stored) as Partial<Mark>;
    const age = Date.now() - (typeof mark.at === "number" ? mark.at : Number.NaN);
    return mark.action === action && mark.ids === idsOf(pathname) && age >= 0 && age < MAX_AGE_MS;
  } catch {
    return false;
  }
}
