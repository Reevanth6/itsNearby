import { useSyncExternalStore } from "react";
import { apiBaseUrl } from "@/lib/api";
import { ApiError, problemOf } from "@/lib/api-problem";
import { apiFetch } from "@/lib/faults/steps";
import type { Locale } from "@/lib/i18n";
import { randomId } from "@/lib/random-id";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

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

/** API-10.1: `resendAvailableAt` is the API's resend wait (OD-05 config); never copied here. */
export type Challenge = { challengeId: string; maskedPhone: string; resendAvailableAt: string };

/**
 * The access token and who it belongs to: what verify and refresh return, minus the refresh token.
 */
type Access = { accessToken: string; accessExpiresAt: string; user: SessionUser };

type TabMessage = { type: "signed-in"; access: Access } | { type: "signed-out" };

export { ApiError, type FieldProblem } from "@/lib/api-problem";

/** The consents every account needs (ID-02.0, LEG-02, LEG-04); the sign-in form collects them. */
const REQUIRED_CONSENTS = ["TERMS", "PRIVACY", "AGE_18_PLUS"] as const;

const DEVICE_KEY = "itsnearby.deviceId";
const HINT_KEY = "itsnearby.signedIn";
const REFRESH_LOCK = "itsnearby-refresh";
const CHANNEL_NAME = "itsnearby-auth";
// Refresh a little before expiry, so a request never leaves with a token that dies on the way.
const EARLY_REFRESH_MS = 30_000;
// A stalled request on a slow network must not hold the cross-tab refresh lock or the form.
const API_TIMEOUT_MS = 15_000;

const UNKNOWN: Session = { status: "unknown", user: null };
const GUEST: Session = { status: "guest", user: null };

let session: Session = UNKNOWN;
let access: { token: string; expiresAt: number } | null = null;
let inFlightRefresh: Promise<string | null> | null = null;
let restoring: Promise<void> | null = null;
let memoryDeviceId: string | null = null;
let channel: BroadcastChannel | null | undefined;
const listeners = new Set<() => void>();

// --- session state, for React (useSyncExternalStore) ------------------------------------------

export function getSession(): Session {
  return session;
}

export function subscribe(listener: () => void): () => void {
  tabChannel(); // start listening to the other tabs as soon as anything shows the session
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

function adopt(next: Access, announce: boolean): void {
  access = { token: next.accessToken, expiresAt: Date.parse(next.accessExpiresAt) };
  rememberSignedIn(true);
  setSession({ status: "signed-in", user: next.user });
  if (announce) tabChannel()?.postMessage({ type: "signed-in", access: next } satisfies TabMessage);
}

function forget(announce: boolean): void {
  access = null;
  rememberSignedIn(false);
  setSession(GUEST);
  if (announce) tabChannel()?.postMessage({ type: "signed-out" } satisfies TabMessage);
}

// DEC-009: tabs share the new access token (and sign-outs), so one refresh serves every tab.
function tabChannel(): BroadcastChannel | null {
  if (channel === undefined) {
    channel = typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(CHANNEL_NAME);
    channel?.addEventListener("message", (event: MessageEvent<TabMessage>) => {
      if (event.data.type === "signed-in") adopt(event.data.access, false);
      else forget(false);
    });
  }
  return channel;
}

// --- browser storage: conveniences only, never the session itself -----------------------------

/** A random id per browser for the per-device OTP limits (DB-01.1); in memory if storage fails. */
function deviceId(): string {
  try {
    const stored = localStorage.getItem(DEVICE_KEY);
    if (stored) return stored;
    const created = randomId();
    localStorage.setItem(DEVICE_KEY, created);
    return created;
  } catch {
    memoryDeviceId ??= randomId();
    return memoryDeviceId;
  }
}

// "This browser signed in": guests skip the refresh on page load. Not a secret: the cookie is.
function rememberSignedIn(isSignedIn: boolean): void {
  try {
    if (isSignedIn) localStorage.setItem(HINT_KEY, "1");
    else localStorage.removeItem(HINT_KEY);
  } catch {
    // Storage blocked (private mode): the session works in this page; a reload asks again.
  }
}

function signedInBefore(): boolean {
  try {
    return localStorage.getItem(HINT_KEY) === "1";
  } catch {
    return false;
  }
}

// --- API calls ---------------------------------------------------------------------------------

type CallOptions = {
  method?: string;
  body?: unknown;
  headers?: Record<string, string>;
  signal?: AbortSignal;
};

/**
 * A call made for one person's task (ST-053 design §30.1 item 3): nothing is sent once `signal`
 * aborts, nor when someone else is signed in by the time the token is read (401).
 */
export type CallGuard = { signal: AbortSignal; userId: string };

async function call(path: string, options: CallOptions = {}): Promise<Response> {
  const headers: Record<string, string> = { ...options.headers };
  // Only with a body: logout reads an optional JSON body; an empty one with this header is 400.
  if (options.body !== undefined) headers["Content-Type"] = "application/json";
  let response: Response;
  try {
    response = await apiFetch(`${apiBaseUrl()}${path}`, {
      method: options.method ?? "POST",
      credentials: "include",
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal:
        options.signal === undefined
          ? timeoutSignal(API_TIMEOUT_MS)
          : firstSignal([options.signal, timeoutSignal(API_TIMEOUT_MS)]),
    });
  } catch {
    // Unreachable, or timed out: either way the user should check the connection and retry.
    throw new ApiError(0, "network", null);
  }
  if (!response.ok) throw await problemOf(response);
  return response;
}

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
  return call(path, {
    signal: guard?.signal,
    ...options,
    headers: { ...options.headers, Authorization: `Bearer ${token}` },
  });
}

/** A signed-in GET; an ApiError as for every call, 401 `unauthenticated` when signed out. */
export function getWithSession(path: string, guard?: CallGuard): Promise<Response> {
  return withToken(path, { method: "GET" }, guard);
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
    if (error instanceof ApiError && error.code === INVALID_STATE)
      for (const listener of stateRefusalListeners) listener(path);
    throw error;
  });
}

const INVALID_STATE = "invalid_state_transition";
const stateRefusalListeners = new Set<(path: string) => void>();

/**
 * Told, with its path, when a signed-in change is refused for the state of what it is about:
 * someone changed that
 * state since the page was read, such as staff suspending a business (ST-081 security review).
 */
export function onStateRefusal(listener: (path: string) => void): () => void {
  stateRefusalListeners.add(listener);
  return () => stateRefusalListeners.delete(listener);
}

/** The purposes a step-up grant is asked for (API-10.6); the API checks each action's own. */
export type StepUpPurpose = "ADMIN_ACTION";

/**
 * API-10.1 with STEP_UP: a code to the signed-in user's own phone, +91 and the 10 digits typed. It
 * unlocks `purpose` and nothing else (ST-115).
 */
export async function startStepUp(
  mobile: string,
  locale: Locale,
  purpose: StepUpPurpose,
): Promise<Challenge> {
  const response = await withToken("/v1/auth/otp/challenges", {
    body: { phone: `+91${mobile}`, purpose: "STEP_UP", stepUpPurpose: purpose, locale },
    headers: { "X-Device-Id": deviceId() },
  });
  return (await response.json()) as Challenge;
}

/** API-10.6: the code confirms it's the user; the token goes with one action, within minutes. */
export async function grantStepUp(
  challengeId: string,
  code: string,
  purpose: StepUpPurpose,
): Promise<string> {
  const response = await withToken("/v1/auth/step-up", { body: { challengeId, code, purpose } });
  const { stepUpToken } = (await response.json()) as { stepUpToken: string };
  return stepUpToken;
}

/** API-10.1: send a sign-in code to +91 and the 10 digits. */
export async function startChallenge(mobile: string, locale: Locale): Promise<Challenge> {
  const response = await call("/v1/auth/otp/challenges", {
    body: { phone: `+91${mobile}`, purpose: "LOGIN", locale },
    headers: { "X-Device-Id": deviceId() },
  });
  return (await response.json()) as Challenge;
}

/**
 * API-10.2: send the same challenge's code again (the API picks the message language from
 * Accept-Language).
 */
export async function resendChallenge(
  challengeId: string,
  locale: Locale,
): Promise<{ resendAvailableAt: string }> {
  const response = await call(`/v1/auth/otp/challenges/${encodeURIComponent(challengeId)}/resend`, {
    headers: { "Accept-Language": locale },
  });
  return (await response.json()) as { resendAvailableAt: string };
}

/**
 * API-10.3 as a WEB client: the refresh token arrives as the cookie, the access token stays here.
 */
export async function verifyCode(challengeId: string, code: string): Promise<void> {
  const id = deviceId();
  const response = await call("/v1/auth/otp/verify", {
    body: { challengeId, code, deviceId: id, clientType: "WEB" },
    headers: { "X-Device-Id": id },
  });
  adopt(accessOf(await response.json()), true);
}

/**
 * API-10.9: record the consents the user just ticked, for the policy versions in force, but only
 * those the account is missing (a returning user on the current versions adds no rows).
 */
export async function recordRequiredConsents(): Promise<void> {
  const response = await withToken("/v1/me/consents", { method: "GET" });
  const current = (await response.json()) as {
    missing: string[];
    currentVersions: Record<string, string>;
  };
  const missing = REQUIRED_CONSENTS.filter((type) => current.missing.includes(type));
  if (missing.length === 0) return;
  await withToken("/v1/me/consents", {
    method: "PUT",
    body: {
      consents: missing.map((type) => ({
        type,
        granted: true,
        policyVersion: current.currentVersions[type],
      })),
    },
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
 * detection would sign the user out everywhere (DEC-009, DB-01.2). Null when the session is gone.
 */
export function refreshSession(): Promise<string | null> {
  if (inFlightRefresh) return inFlightRefresh;
  const tokenBeforeLock = access?.token;
  inFlightRefresh = oneTabAtATime(async () => {
    // While this tab waited for the lock, another may have refreshed and shared its token.
    if (access && access.token !== tokenBeforeLock) return access.token;
    try {
      const response = await call("/v1/auth/token/refresh", { body: {} });
      const next = accessOf(await response.json());
      adopt(next, true);
      return next.accessToken;
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        forget(true); // the cookie is gone or dead, in every tab
        return null;
      }
      throw error;
    }
  }).finally(() => {
    inFlightRefresh = null;
  });
  return inFlightRefresh;
}

/** On page load: a browser that signed in before gets its session back from the cookie. */
export function restoreSession(): Promise<void> {
  restoring ??= (async () => {
    if (session.status !== "unknown") return;
    if (!signedInBefore()) return setSession(GUEST);
    try {
      await refreshSession();
    } catch {
      // API unreachable or refusing: show the guest view; the next page load tries again.
      if (session.status === "unknown") setSession(GUEST);
    }
  })();
  return restoring;
}

/**
 * API-10.5. Page script can't remove the HttpOnly cookie, so the API must: with an expired access
 * token this refreshes first (DEC-009). This tab and the others are signed out even if the API
 * can't be reached. `allDevices` ends every session of the account, this one too (DEC-060 item 6).
 */
export async function signOut(options: { allDevices?: boolean } = {}): Promise<void> {
  try {
    await withToken("/v1/auth/logout", options.allDevices ? { body: { allDevices: true } } : {});
  } catch {
    // Already signed out on the server, or unreachable: the local sign-out below still happens.
  } finally {
    forget(true);
  }
}

async function oneTabAtATime<T>(work: () => Promise<T>): Promise<T> {
  // Only ever called from the browser (effects and event handlers). Web Locks need a secure context
  // (https, or localhost in development); without them, only this tab is serialised.
  const locks = navigator.locks as LockManager | undefined;
  return locks ? await locks.request(REFRESH_LOCK, work) : work();
}

function accessOf(body: unknown): Access {
  const { accessToken: token, accessExpiresAt, user } = body as Access;
  return { accessToken: token, accessExpiresAt, user };
}
