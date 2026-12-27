import { randomId } from "@/lib/random-id";

// What the web sign-in keeps in the browser's storage (ST-013): conveniences only, never the
// session itself, whose refresh token is a cookie that page script can't read (DEC-009).

const DEVICE_KEY = "itsnearby.deviceId";
const HINT_KEY = "itsnearby.signedIn";

let memoryDeviceId: string | null = null;

/** A random id per browser for the per-device OTP limits (DB-01.1); in memory if storage fails. */
export function deviceId(): string {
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

/** Names this browser to the per-device limits (DB-01.1). */
export const deviceHeader = () => ({ "X-Device-Id": deviceId() });

// "This browser signed in": guests skip the refresh on page load. Not a secret: the cookie is.
export function rememberSignedIn(isSignedIn: boolean): void {
  try {
    if (isSignedIn) localStorage.setItem(HINT_KEY, "1");
    else localStorage.removeItem(HINT_KEY);
  } catch {
    // Storage blocked: the session works in this page; a reload asks again.
  }
}

export function signedInBefore(): boolean {
  try {
    return localStorage.getItem(HINT_KEY) === "1";
  } catch {
    return false;
  }
}
