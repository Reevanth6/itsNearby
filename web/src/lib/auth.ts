import { useSyncExternalStore } from "react";
import { call, type CallOptions } from "@/lib/api-call";
import { ApiError } from "@/lib/api-problem";
import { deviceId, rememberSignedIn, signedInBefore } from "@/lib/auth-storage";
import { noting } from "@/lib/left-renewal";
import { forgetArea } from "@/lib/location";
import { notingMissingConsents } from "@/lib/missing-consents";
import { loadPage } from "@/lib/navigate";
import { oneTabAtATime } from "@/lib/one-tab";
import { forgetKeptPoints } from "@/lib/search-arrival";
import {
  dropUnstoredNote,
  noteSignOut,
  pendingSignOut,
  settleSignOut,
  showSignOutNote,
  type SignOutNote,
  type SignOutScope,
} from "@/lib/sign-out-note";
import { tellStateRefusal } from "@/lib/state-refusal";

// Web sign-in (ST-013, ID-02, DEC-009). The API keeps the refresh token in an HttpOnly cookie that
// page script never sees; the access token lives only in this module's memory. Every call sends
// credentials so the cookie flows on refresh.

export type SessionUser = {
  id: string;
  phoneMasked: string;
  displayName: string | null;
  preferredLocale: string;
};

export type Session =
  | { status: "unknown"; user: null }
  | { status: "guest"; user: null }
  | { status: "signed-in"; user: SessionUser };

/** The access token and whose it is: what verify and refresh return, less the refresh token. */
type Access = { accessToken: string; accessExpiresAt: string; user: SessionUser };

/** They carry what the other tabs need: a tab may read the shared storage a moment late. */
type TabMessage =
  | { type: "signed-in"; access: Access; isNewSession: boolean }
  | { type: "signed-out" }
  | { type: "sign-out-settled"; note: SignOutNote | null };
type HeldToken = { token: string; expiresAt: number };

export { ApiError, type FieldProblem } from "@/lib/api-problem";
export { deviceHeader } from "@/lib/auth-storage";
export { resendChallenge, startChallenge, type Challenge } from "@/lib/sign-in-codes";
export { onStateRefusal } from "@/lib/state-refusal";

const CHANNEL_NAME = "itsnearby-auth";
// Refresh a little before expiry, so a request never leaves with a token that dies on the way.
const EARLY_REFRESH_MS = 30_000;

const UNKNOWN: Session = { status: "unknown", user: null };
const GUEST: Session = { status: "guest", user: null };

let session: Session = UNKNOWN;
let access: HeldToken | null = null;
/** The token of the session being signed out: for the API to end it, and nothing else. */
let ending: HeldToken | null = null;
let inFlightRefresh: Promise<string | null> | null = null;
let restoring: Promise<void> | null = null;
let channel: BroadcastChannel | null | undefined;
const listeners = new Set<() => void>();

// --- session state, for React (useSyncExternalStore) ------------------------------------------

export function getSession(): Session {
  return session;
}

export function subscribe(listener: () => void): () => void {
  tabChannel(); // start listening to the other tabs as soon as anything shows the session
  window.addEventListener("pageshow", onPageShow); // and to Back; added twice, it counts once
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** The current session; the server render always sees `unknown`. */
export function useSession(): Session {
  return useSyncExternalStore(subscribe, getSession, () => UNKNOWN);
}

function setSession(next: Session): void {
  session = next;
  listeners.forEach((listener) => listener());
}

function adopt(next: Access): void {
  access = heldFrom(next);
  ending = null;
  rememberSignedIn(true);
  setSession({ status: "signed-in", user: next.user });
}

function adoptEverywhere(next: Access, isNewSession: boolean): void {
  adopt(next);
  tell({ type: "signed-in", access: next, isNewSession });
}

const tell = (message: TabMessage) => tabChannel()?.postMessage(message);

/** A session is over: the next person here doesn't start from its area (LOC-01.8, DEC-101). */
function forget(announce: boolean): void {
  // First, as the pages search again as a guest the moment they hear of it.
  forgetArea();
  forgetKeptPoints();
  becomeGuest();
  if (announce) tell({ type: "signed-out" });
}

function becomeGuest(): void {
  ending = access ?? ending;
  access = null;
  rememberSignedIn(false);
  setSession(GUEST);
}

/**
 * Back can show a page as it was left, one that heard of no sign-out meanwhile (BUG-063). If it
 * shows a person's things it drops them, and knows no session until `loadPage` loads a document.
 */
function onPageShow(event: PageTransitionEvent): void {
  if (!event.persisted || session.status !== "signed-in") return;
  setSession(UNKNOWN);
  loadPage(`${window.location.pathname}${window.location.search}`);
}

const heldFrom = (next: Access): HeldToken => ({
  token: next.accessToken,
  expiresAt: Date.parse(next.accessExpiresAt),
});

// DEC-009: tabs share the new access token (and sign-outs), so one refresh serves every tab.
function tabChannel(): BroadcastChannel | null {
  if (channel === undefined) {
    channel = typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(CHANNEL_NAME);
    channel?.addEventListener("message", (event: MessageEvent<TabMessage>) => {
      onTabMessage(event.data);
    });
  }
  return channel;
}

function onTabMessage(message: TabMessage): void {
  if (message.type === "signed-in") {
    dropUnstoredNote();
    if (message.isNewSession || pendingSignOut() === null) adopt(message.access);
    // Renewed before a sign-out that is noted by now: it is the session to end.
    else ending = heldFrom(message.access);
  } else if (message.type === "signed-out") {
    forget(false);
    // The tab that signs out may be closed before the API answers: then this one goes on.
    void finishSignOut();
  } else showSignOutNote(message.note);
}

// --- API calls ---------------------------------------------------------------------------------

/**
 * A call made for one person's task (ST-053 design §30.1 item 3): nothing is sent once `signal`
 * aborts, nor when someone else is signed in by the time the token is read (401).
 */
export type CallGuard = { signal: AbortSignal; userId: string };

async function withToken(
  path: string,
  options: CallOptions = {},
  guard?: CallGuard,
): Promise<Response> {
  const token = await accessToken();
  if (token === null) throw new ApiError(401, "unauthenticated", null);
  if (guard !== undefined && session.user?.id !== guard.userId) {
    throw new ApiError(401, "unauthenticated", null);
  }
  const send = () =>
    call(path, {
      signal: guard?.signal,
      ...options,
      headers: { ...options.headers, Authorization: `Bearer ${token}` },
    });
  return notingMissingConsents(session.user?.id, options.method === "GET", send);
}

/** A signed-in GET; an ApiError as for every call, 401 `unauthenticated` when signed out. */
export function getWithSession(
  path: string,
  guard?: CallGuard,
  options: Pick<CallOptions, "headers" | "timeoutMs"> = {},
): Promise<Response> {
  return withToken(path, { ...options, method: "GET" }, guard);
}

/**
 * A POST open to guests and signed-in users alike (a grievance, ST-080): signed in, it goes with the
 * access token; either way with the device id, which the guest limits count (design §10).
 */
export async function postAsGuestOrUser(
  path: string,
  body: unknown,
  headers: Record<string, string> = {},
): Promise<Response> {
  const token = session.status === "signed-in" ? await accessToken() : null;
  return call(path, {
    body,
    headers: {
      ...headers,
      "X-Device-Id": deviceId(),
      ...(token === null ? {} : { Authorization: `Bearer ${token}` }),
    },
  });
}

/** A signed-in change: a DELETE, or a PUT, PATCH or POST with a JSON body (and a step-up token). */
export function sendWithSession(
  path: string,
  method: "DELETE" | "PUT" | "PATCH" | "POST",
  body?: unknown,
  headers?: Record<string, string>,
  guard?: CallGuard,
): Promise<Response> {
  return withToken(path, { method, body, headers }, guard).catch((error: unknown) => {
    if (error instanceof ApiError && error.code === INVALID_STATE) tellStateRefusal(path);
    throw error;
  });
}

const INVALID_STATE = "invalid_state_transition";

/**
 * API-10.3 as a WEB client: the refresh token arrives as the cookie, the access token stays here.
 * A sign-out still waiting is finished first: its late answer would remove the new cookie. If it
 * can't be, the new cookie takes the old one's place, so in this browser that session is over.
 */
export async function verifyCode(challengeId: string, code: string): Promise<void> {
  await finishSignOut();
  const id = deviceId();
  await oneTabAtATime(async () => {
    const response = await call("/v1/auth/otp/verify", {
      body: { challengeId, code, deviceId: id, clientType: "WEB" },
      headers: { "X-Device-Id": id },
    });
    const next = accessOf(await response.json());
    settleSignOut("this");
    adoptEverywhere(next, true);
    showSignOutNote();
  });
}

/** A usable access token, refreshed first if missing or about to expire; null when signed out. */
export function accessToken(): Promise<string | null> {
  if (access && access.expiresAt - Date.now() > EARLY_REFRESH_MS)
    return Promise.resolve(access.token);
  return refreshSession();
}

/**
 * The access token held now, never refreshed; null when there is none or it has expired. A contact
 * click's event uses it so the dialer never waits for a refresh (ST-042 architect review §11).
 */
export function currentAccessToken(): string | null {
  return access && access.expiresAt > Date.now() ? access.token : null;
}

/**
 * API-10.4 with the cookie. One refresh at a time in this tab (a shared promise) and across tabs (a
 * Web Lock), because two overlapping refreshes would present the same cookie twice and reuse
 * detection would sign the user out everywhere (DEC-009, DB-01.2). Null when the session is gone,
 * and while a sign-out waits for the API: what the person ended is never taken up again.
 */
export function refreshSession(): Promise<string | null> {
  if (inFlightRefresh) return inFlightRefresh;
  const tokenBeforeLock = access?.token;
  inFlightRefresh = oneTabAtATime(async () => {
    if (pendingSignOut() === null) {
      // While this tab waited for the lock, another may have refreshed and shared its token.
      if (access && access.token !== tokenBeforeLock) return access.token;
      const next = await renewed();
      // Read again: the person may have signed out while the API answered.
      if (next !== null && pendingSignOut() === null) {
        adoptEverywhere(next, false);
        return next.accessToken;
      }
      // Then it is the session to end: the renewal has ended the one before it.
      if (next !== null) ending = heldFrom(next);
    }
    // Signed out, or the cookie is gone or dead. Told once: a guest's calls ask nothing more.
    if (session.status !== "guest") {
      forget(true);
      void finishSignOut(); // of a tab that was closed, if there is one: after this turn
    }
    return null;
  }).finally(() => {
    inFlightRefresh = null;
  });
  return inFlightRefresh;
}

/**
 * A new access token for the cookie; null when it opens no session. The API takes each refresh
 * token once, so its answer must reach the browser though the page is left (BUG-070).
 */
const renewed = (): Promise<Access | null> =>
  noting(async () => {
    try {
      const response = await call("/v1/auth/token/refresh", { body: {}, keepalive: true });
      return accessOf(await response.json());
    } catch (error) {
      if (isUnauthenticated(error)) return null;
      throw error;
    }
  });

const isUnauthenticated = (error: unknown) => error instanceof ApiError && error.status === 401;

/**
 * On page load: a browser that signed in before gets its session back from the cookie; one whose
 * sign-out still waits for the API is a guest at once, and asks it again.
 */
export function restoreSession(): Promise<void> {
  restoring ??= (async () => {
    if (session.status !== "unknown") return;
    if (pendingSignOut() !== null) {
      // The area went with the sign-out: one that is here now is of who came after.
      becomeGuest();
      return finishSignOut();
    }
    showSignOutNote();
    if (!signedInBefore()) return setSession(GUEST);
    try {
      await refreshSession();
    } catch {
      // API unreachable or refusing: the next page load tries again.
    }
    if (session.status === "unknown") setSession(GUEST);
  })();
  return restoring;
}

/**
 * API-10.5. Page script can't remove the HttpOnly cookie, so the API must. This tab and the others
 * are signed out at once, whatever the API says; until it confirms, the sign-out stays noted and
 * is asked for again (`finishSignOut`). `allDevices` ends every session of the account, this one
 * too (DEC-060 item 6).
 */
export async function signOut(options: { allDevices?: boolean } = {}): Promise<void> {
  noteSignOut(options.allDevices ? "all" : "this");
  forget(true);
  await finishSignOut();
}

/**
 * Asks the API to end the session of a sign-out that still waits, if there is one, under the lock
 * of the refreshes, so the two never use the cookie at once. Never throws: what the API doesn't
 * confirm stays noted, and `useSignOutNote` says so.
 */
export async function finishSignOut(): Promise<void> {
  if (pendingSignOut() !== null)
    await oneTabAtATime(async () => {
      const scope = pendingSignOut();
      // Another tab finished it while this one waited; someone may have signed in since.
      if (scope === null) return;
      try {
        const note = settleSignOut(await endSession(scope));
        ending = null;
        tell({ type: "sign-out-settled", note });
      } catch {
        // Unreachable, or refusing for now (429, 5xx).
      }
    });
  showSignOutNote();
}

/** Ends it with the token held, else with a new one; returns what the API said is over. */
async function endSession(scope: SignOutScope): Promise<SignOutScope> {
  if (ending !== null && ending.expiresAt > Date.now() && (await isEndedWith(ending.token, scope)))
    return scope;
  const next = await renewed();
  // No session behind the cookie: this one is over. Of the other devices that says nothing.
  if (next === null) return "this";
  ending = heldFrom(next);
  if (!(await isEndedWith(ending.token, scope))) throw new Error("A new token was refused");
  return scope;
}

async function isEndedWith(token: string, scope: SignOutScope): Promise<boolean> {
  try {
    await call("/v1/auth/logout", {
      body: scope === "all" ? { allDevices: true } : undefined,
      headers: { Authorization: `Bearer ${token}` },
    });
    return true;
  } catch (error) {
    if (isUnauthenticated(error)) return false;
    throw error;
  }
}

function accessOf(body: unknown): Access {
  const { accessToken: token, accessExpiresAt, user } = body as Access;
  return { accessToken: token, accessExpiresAt, user };
}
