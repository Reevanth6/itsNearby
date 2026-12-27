import { useSyncExternalStore } from "react";

// API-10.5, DEC-097: page script can't remove the refresh cookie, only the API can. So a sign-out
// is noted here, for every tab and the next page load, until the API has confirmed it.

/** What a sign-out ends: this browser's session, or every session of the account. */
export type SignOutScope = "this" | "all";

/**
 * A sign-out that waits for the API; or `others`: this browser's session is over, but whether the
 * other devices were signed out, as the person asked, nobody could say.
 */
export type SignOutNote = SignOutScope | "others";

const NOTE_KEY = "itsnearby.signOut";

/** Only what the browser's storage refused to keep (full, or blocked): this page still knows. */
let unstored: SignOutNote | null = null;
let shown: SignOutNote | null = null;
const listeners = new Set<() => void>();

function read(): SignOutNote | null {
  if (unstored !== null) return unstored;
  try {
    const stored = localStorage.getItem(NOTE_KEY);
    return stored === null || stored === "all" || stored === "others" ? stored : "this";
  } catch {
    return null;
  }
}

function write(note: SignOutNote | null): void {
  unstored = null;
  try {
    if (note === null) localStorage.removeItem(NOTE_KEY);
    else localStorage.setItem(NOTE_KEY, note);
  } catch {
    unstored = note;
  }
}

/** The sign-out the API hasn't confirmed yet, made in any tab: the session isn't to be used. */
export function pendingSignOut(): SignOutScope | null {
  const note = read();
  return note === "others" ? null : note;
}

/**
 * Notes a sign-out, before the API is asked; never less than what waits already. What was told of
 * an earlier one goes: this one begins anew.
 */
export function noteSignOut(scope: SignOutScope): void {
  write(pendingSignOut() === "all" ? "all" : scope);
  showSignOutNote(null);
}

/** This browser's session is over; `confirmed` is what the API said is. Returns what is left. */
export function settleSignOut(confirmed: SignOutScope): SignOutNote | null {
  const pending = pendingSignOut();
  if (pending !== null) write(pending === "all" && confirmed === "this" ? "others" : null);
  return read();
}

/** Someone signed in, in another tab: what only this page noted was of the session before. */
export function dropUnstoredNote(): void {
  unstored = null;
}

/** Tells the person how things stand, once the API was asked: not while its answer is awaited. */
export function showSignOutNote(note = read()): void {
  shown = note;
  listeners.forEach((listener) => listener());
}

/** The person has read of the other devices. A sign-out noted since, in any tab, still waits. */
export function dismissSignOutNote(): void {
  if (read() === "others") write(null);
  showSignOutNote(null);
}

/** What to tell of the last sign-out; null when it is finished, or there is none. */
export function useSignOutNote(): SignOutNote | null {
  return useSyncExternalStore(
    subscribe,
    () => shown,
    () => null,
  );
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}
