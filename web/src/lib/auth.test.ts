import { act, renderHook } from "@testing-library/react";
import { createElement } from "react";
import { renderToString } from "react-dom/server";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-013, DEC-009: the web session. The refresh token is an HttpOnly cookie the API manages; the
// access token lives in memory; refreshes run one at a time across tabs and tabs share the result.

type Auth = typeof import("./auth");

const API = "http://localhost:5080";
const MINUTE = 60_000;

class FakeChannel {
  static opened: FakeChannel[] = [];
  readonly posted: unknown[] = [];
  private readonly listeners: ((event: MessageEvent) => void)[] = [];

  constructor(readonly name: string) {
    FakeChannel.opened.push(this);
  }

  addEventListener(_type: "message", listener: (event: MessageEvent) => void): void {
    this.listeners.push(listener);
  }

  postMessage(data: unknown): void {
    this.posted.push(data);
  }

  /** A message from another tab. */
  deliver(data: unknown): void {
    this.listeners.forEach((listener) => listener({ data } as MessageEvent));
  }
}

const user = {
  id: "0193b000-0000-7000-8000-0000000000aa",
  phoneMasked: "+91******0001",
  displayName: null,
  preferredLocale: "en",
};

function signedInBody(accessToken: string, expiresInMs = 15 * MINUTE) {
  return {
    accessToken,
    accessExpiresAt: new Date(Date.now() + expiresInMs).toISOString(),
    refreshToken: null, // a WEB client's refresh token is the cookie (DEC-009)
    refreshExpiresAt: new Date(Date.now() + 30 * 24 * 60 * MINUTE).toISOString(),
    user: { ...user, roles: [], hasProviderAccess: false },
    isNewUser: false,
  };
}

const accessOf = (body: ReturnType<typeof signedInBody>) => ({
  accessToken: body.accessToken,
  accessExpiresAt: body.accessExpiresAt,
  user: body.user,
});

function json(status: number, body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", ...headers },
  });
}

const problem = (status: number, code: string, headers: Record<string, string> = {}) =>
  json(status, { status, code, detail: "…" }, headers);

let auth: Auth;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

function channel(): FakeChannel {
  return FakeChannel.opened[0];
}

function requestAt(index: number): { url: string; init: RequestInit } {
  const [url, init] = fetchMock.mock.calls[index];
  return { url: String(url), init: init! };
}

function headersAt(index: number): Record<string, string> {
  return requestAt(index).init.headers as Record<string, string>;
}

function bodyAt(index: number): unknown {
  return JSON.parse(requestAt(index).init.body as string);
}

async function signIn(accessToken = "access-1", expiresInMs = 15 * MINUTE): Promise<void> {
  fetchMock.mockResolvedValueOnce(json(200, signedInBody(accessToken, expiresInMs)));
  await auth.verifyCode("challenge-1", "123456");
}

function withLocks(): { names: string[] } {
  const names: string[] = [];
  let queue = Promise.resolve();
  const locks = {
    // An exclusive lock: callbacks run one after another, like navigator.locks.
    request: (name: string, work: () => Promise<unknown>) => {
      names.push(name);
      const run = queue.then(work);
      queue = run.then(
        () => undefined,
        () => undefined,
      );
      return run;
    },
  };
  Object.defineProperty(navigator, "locks", { value: locks, configurable: true });
  return { names };
}

beforeEach(async () => {
  localStorage.clear();
  FakeChannel.opened = [];
  vi.stubGlobal("BroadcastChannel", FakeChannel);
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  vi.resetModules();
  auth = await import("./auth");
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  Reflect.deleteProperty(navigator, "locks");
});

describe("sign-in calls (API-10.1 to 10.3)", () => {
  it("asks for a LOGIN code for the +91 number, with this browser's device id", async () => {
    const created = {
      challengeId: "challenge-1",
      expiresAt: "2026-12-01T10:05:00Z",
      resendAvailableAt: "2026-12-01T10:00:30Z",
      maskedPhone: "+91******0001",
    };
    fetchMock.mockResolvedValueOnce(json(202, created));

    const challenge = await auth.startChallenge("9999900001", "kn");

    expect(challenge).toEqual(created);
    const { url, init } = requestAt(0);
    expect(url).toBe(`${API}/v1/auth/otp/challenges`);
    expect(init.method).toBe("POST");
    expect(init.credentials).toBe("include");
    // A stalled request must not hold the cross-tab refresh lock or the form (15 s timeout).
    expect(init.signal).toBeInstanceOf(AbortSignal);
    expect(bodyAt(0)).toEqual({ phone: "+919999900001", purpose: "LOGIN", locale: "kn" });
    expect(headersAt(0)).toEqual({
      "X-Device-Id": localStorage.getItem("itsnearby.deviceId"),
      "Content-Type": "application/json",
    });
  });

  it("resends in the page language, with no body, and returns the API's next resend time", async () => {
    fetchMock.mockResolvedValueOnce(json(202, { resendAvailableAt: "2026-12-01T10:00:30Z" }));

    const resent = await auth.resendChallenge("challenge-1", "kn");

    expect(resent).toEqual({ resendAvailableAt: "2026-12-01T10:00:30Z" });
    expect(requestAt(0).url).toBe(`${API}/v1/auth/otp/challenges/challenge-1/resend`);
    expect(requestAt(0).init.body).toBeUndefined();
    expect(headersAt(0)).toEqual({ "Accept-Language": "kn" });
  });

  it("verifies as a WEB client and keeps only the access token, sharing it with the other tabs", async () => {
    const body = signedInBody("access-1");
    fetchMock.mockResolvedValueOnce(json(200, body));
    const listener = vi.fn();
    auth.subscribe(listener);

    await auth.verifyCode("challenge-1", "123456");

    const deviceId = localStorage.getItem("itsnearby.deviceId");
    expect(bodyAt(0)).toEqual({
      challengeId: "challenge-1",
      code: "123456",
      deviceId,
      clientType: "WEB",
    });
    expect(headersAt(0)["X-Device-Id"]).toBe(deviceId);
    expect(auth.getSession()).toEqual({ status: "signed-in", user: body.user });
    expect(listener).toHaveBeenCalled();
    expect(localStorage.getItem("itsnearby.signedIn")).toBe("1");
    // The tab message carries no refresh token and nothing else from the response.
    expect(channel().name).toBe("itsnearby-auth");
    expect(channel().posted).toEqual([
      { type: "signed-in", access: accessOf(body), isNewSession: true },
    ]);
  });

  it("keeps one device id per browser", async () => {
    fetchMock.mockImplementation(async () => json(202, { challengeId: "c", maskedPhone: "m" }));

    await auth.startChallenge("9999900001", "en");
    await auth.startChallenge("9999900001", "en");

    expect(headersAt(0)["X-Device-Id"]).toMatch(/^[0-9a-f-]{36}$/);
    expect(headersAt(1)["X-Device-Id"]).toBe(headersAt(0)["X-Device-Id"]);
  });

  it("keeps the device id in memory when storage is blocked", async () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new DOMException("blocked", "SecurityError");
    });
    fetchMock.mockImplementation(async () => json(202, { challengeId: "c", maskedPhone: "m" }));

    await auth.startChallenge("9999900001", "en");
    await auth.startChallenge("9999900001", "en");

    expect(headersAt(0)["X-Device-Id"]).toMatch(/^[0-9a-f-]{36}$/);
    expect(headersAt(1)["X-Device-Id"]).toBe(headersAt(0)["X-Device-Id"]);
  });

  it("makes a device id where crypto.randomUUID is missing (iOS 15.3 and older)", async () => {
    Object.defineProperty(crypto, "randomUUID", { value: undefined, configurable: true });
    fetchMock.mockResolvedValueOnce(json(202, { challengeId: "c", maskedPhone: "m" }));

    try {
      await auth.startChallenge("9999900001", "en");
    } finally {
      Reflect.deleteProperty(crypto, "randomUUID");
    }

    expect(headersAt(0)["X-Device-Id"]).toMatch(/^[0-9a-f]{32}$/);
  });

  it("still times requests out where AbortSignal.timeout is missing (iOS 15)", async () => {
    // Without the fallback every call there would fail as "network" (architect review, ST-013).
    const timeout = AbortSignal.timeout;
    Object.defineProperty(AbortSignal, "timeout", { value: undefined, configurable: true });
    vi.useFakeTimers();
    fetchMock.mockResolvedValueOnce(json(202, { challengeId: "c", maskedPhone: "m" }));

    try {
      await auth.startChallenge("9999900001", "en");
      const signal = requestAt(0).init.signal!;
      expect(signal.aborted).toBe(false);
      vi.advanceTimersByTime(15_000);
      expect(signal.aborted).toBe(true);
    } finally {
      vi.useRealTimers();
      Object.defineProperty(AbortSignal, "timeout", { value: timeout, configurable: true });
    }
  });

  it("still signs in when storage is blocked", async () => {
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new DOMException("blocked", "QuotaExceededError");
    });

    await signIn();

    expect(auth.getSession().status).toBe("signed-in");
  });
});

describe("API problems (03 §4.2)", () => {
  it("carries the problem code, status and Retry-After", async () => {
    fetchMock.mockResolvedValueOnce(problem(429, "rate_limited", { "Retry-After": "42" }));

    const failure = auth.startChallenge("9999900001", "en");

    await expect(failure).rejects.toEqual(
      expect.objectContaining({
        name: "ApiError",
        status: 429,
        code: "rate_limited",
        retryAfterSeconds: 42,
      }),
    );
  });

  it.each([
    ["a body that is not JSON", new Response("<html>Bad gateway</html>", { status: 502 })],
    ["JSON without a code", json(500, { title: "oops" })],
    ["an unreadable Retry-After", problem(503, "unknown", { "Retry-After": "soon" })],
  ])("falls back to `unknown` and no wait for %s", async (_case, response) => {
    fetchMock.mockResolvedValueOnce(response);

    await expect(auth.startChallenge("9999900001", "en")).rejects.toEqual(
      expect.objectContaining({ code: "unknown", retryAfterSeconds: null }),
    );
  });

  it.each([
    ["an unreachable API", new TypeError("Failed to fetch")],
    ["a timeout", new DOMException("The operation timed out.", "TimeoutError")],
  ])("reports %s as `network`", async (_case, failure) => {
    fetchMock.mockRejectedValueOnce(failure);

    await expect(auth.startChallenge("9999900001", "en")).rejects.toEqual(
      expect.objectContaining({ status: 0, code: "network" }),
    );
  });
});

describe("signed-in calls (API-30.7, ST-033)", () => {
  it("sends a GET and a DELETE with the access token and no body", async () => {
    await signIn("access-1");
    fetchMock
      .mockResolvedValueOnce(json(200, { items: [] }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));

    await auth.getWithSession("/v1/me/search-history");
    await auth.sendWithSession("/v1/me/search-history", "DELETE");

    expect(requestAt(1).url).toBe(`${API}/v1/me/search-history`);
    expect(requestAt(1).init.method).toBe("GET");
    expect(headersAt(1)).toEqual({ Authorization: "Bearer access-1" });
    expect(requestAt(2).init.method).toBe("DELETE");
    expect(requestAt(2).init.body).toBeUndefined();
    expect(headersAt(2)).toEqual({ Authorization: "Bearer access-1" });
  });

  it("sends a change's body as JSON", async () => {
    await signIn("access-1");
    fetchMock.mockResolvedValueOnce(json(200, { isRecordingEnabled: false }));

    await auth.sendWithSession("/v1/me/search-history/settings", "PUT", {
      isRecordingEnabled: false,
    });

    expect(requestAt(1).init.method).toBe("PUT");
    expect(headersAt(1)).toEqual({
      Authorization: "Bearer access-1",
      "Content-Type": "application/json",
    });
    expect(bodyAt(1)).toEqual({ isRecordingEnabled: false });
  });

  it("tells who listens when a change is refused for a state, and only then (ST-081)", async () => {
    await signIn("access-1");
    const told = vi.fn();
    const stop = auth.onStateRefusal(told);
    fetchMock.mockResolvedValueOnce(problem(422, "invalid_state_transition"));
    await expect(auth.sendWithSession("/v1/x", "PUT", {})).rejects.toMatchObject({
      code: "invalid_state_transition",
    });
    expect(told.mock.calls).toEqual([["/v1/x"]]);
    fetchMock.mockResolvedValueOnce(problem(412, "version_conflict"));
    await expect(auth.sendWithSession("/v1/x", "PUT", {})).rejects.toThrow();
    stop();
    fetchMock.mockResolvedValueOnce(problem(422, "invalid_state_transition"));
    await expect(auth.sendWithSession("/v1/x", "PUT", {})).rejects.toThrow();
    expect(told).toHaveBeenCalledTimes(1);
  });

  it("notes whom the API refused for missing consents, whatever the call (BUG-038)", async () => {
    await signIn();
    // The module this session's calls tell: each test has its own (resetModules).
    const { consentsGiven, useMissingConsents } = await import("./missing-consents");
    const { result } = renderHook(() => useMissingConsents());
    const refused = async (code: string, send: () => Promise<unknown>) => {
      fetchMock.mockResolvedValueOnce(problem(403, code));
      await act(() => expect(send()).rejects.toMatchObject({ status: 403, code }));
      return result.current.userId;
    };

    expect(await refused("forbidden", () => auth.getWithSession("/v1/x"))).toBeUndefined();
    for (const [send, timesToReadAgain] of [
      [() => auth.sendWithSession("/v1/x", "PUT", {}), 0],
      [() => auth.getWithSession("/v1/x"), 1],
    ] as const) {
      expect(await refused("consent_required", send)).toBe(user.id);
      act(consentsGiven);
      expect(result.current).toEqual({ userId: undefined, timesToReadAgain });
    }
  });

  it("refuses with 401 unauthenticated when there is no session", async () => {
    fetchMock.mockResolvedValueOnce(problem(401, "unauthenticated"));

    await expect(auth.getWithSession("/v1/me/search-history")).rejects.toEqual(
      expect.objectContaining({ status: 401, code: "unauthenticated" }),
    );
  });
});

describe("calls open to guests and users (ST-080 grievances)", () => {
  it("sends a guest's POST with the device id and no token, making no refresh call", async () => {
    fetchMock.mockResolvedValueOnce(json(201, { ticketNumber: "GRV-ABCD2345" }));

    await auth.postAsGuestOrUser(
      "/v1/grievances",
      { category: "OTHER" },
      { "Idempotency-Key": "k1" },
    );

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(requestAt(0).url).toBe(`${API}/v1/grievances`);
    expect(headersAt(0)).toEqual({
      "Idempotency-Key": "k1",
      "X-Device-Id": localStorage.getItem("itsnearby.deviceId"),
      "Content-Type": "application/json",
    });
    expect(bodyAt(0)).toEqual({ category: "OTHER" });
  });

  it("sends a signed-in user's POST with the access token too", async () => {
    await signIn("access-1");
    fetchMock.mockResolvedValueOnce(json(200, { status: "RECEIVED" }));

    await auth.postAsGuestOrUser("/v1/grievances/status", { ticketNumber: "GRV-ABCD2345" });

    expect(headersAt(1)).toEqual(
      expect.objectContaining({
        Authorization: "Bearer access-1",
        "X-Device-Id": expect.any(String),
      }),
    );
  });
});

describe("access token and refresh (API-10.4, DEC-009)", () => {
  it("reuses a fresh access token without calling the API", async () => {
    await signIn("access-1");

    expect(await auth.accessToken()).toBe("access-1");
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("refreshes with the cookie when the token is about to expire", async () => {
    await signIn("access-1", 20_000);
    fetchMock.mockResolvedValueOnce(json(200, signedInBody("access-2")));

    expect(await auth.accessToken()).toBe("access-2");
    expect(requestAt(1).url).toBe(`${API}/v1/auth/token/refresh`);
    expect(requestAt(1).init.credentials).toBe("include");
    expect(bodyAt(1)).toEqual({}); // no token in the body: the cookie carries it
    // The new cookie is taken though the page is left.
    expect(requestAt(1).init.keepalive).toBe(true);
  });

  it("sends one refresh for overlapping callers in a tab", async () => {
    fetchMock.mockResolvedValueOnce(json(200, signedInBody("access-1")));

    const tokens = await Promise.all([
      auth.refreshSession(),
      auth.refreshSession(),
      auth.accessToken(),
    ]);

    expect(tokens).toEqual(["access-1", "access-1", "access-1"]);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("refreshes under a lock shared by every tab", async () => {
    const { names } = withLocks();
    fetchMock.mockResolvedValueOnce(json(200, signedInBody("access-1")));

    await auth.refreshSession();

    expect(names).toEqual(["itsnearby-refresh"]);
  });

  it("uses the token another tab shared while this one waited for the lock", async () => {
    // Two tabs opened at once: the first refreshes and shares; the second must not present the same
    // cookie.
    withLocks();
    auth.subscribe(() => {}); // the page is listening to the other tabs
    let releaseOtherTab!: () => void;
    const otherTabHoldsLock = new Promise<void>((resolve) => (releaseOtherTab = resolve));
    navigator.locks.request("itsnearby-refresh", () => otherTabHoldsLock);
    const shared = signedInBody("from-other-tab");

    const waiting = auth.refreshSession();
    channel().deliver({ type: "signed-in", access: accessOf(shared), isNewSession: false });
    releaseOtherTab();

    expect(await waiting).toBe("from-other-tab");
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("signs every tab out when the cookie is refused", async () => {
    await signIn();
    fetchMock.mockResolvedValueOnce(problem(401, "unauthenticated"));

    expect(await auth.refreshSession()).toBeNull();
    expect(auth.getSession()).toEqual({ status: "guest", user: null });
    expect(localStorage.getItem("itsnearby.signedIn")).toBeNull();
    expect(channel().posted.at(-1)).toEqual({ type: "signed-out" });
  });

  it.each([
    ["a refused origin", problem(403, "forbidden")],
    ["an API error", problem(500, "internal_error")],
  ])("keeps the session on %s and reports it", async (_case, response) => {
    await signIn();
    fetchMock.mockResolvedValueOnce(response);

    await expect(auth.refreshSession()).rejects.toEqual(
      expect.objectContaining({ status: response.status }),
    );
    expect(auth.getSession().status).toBe("signed-in");
  });

  it("runs the refresh directly where Web Locks are missing", async () => {
    fetchMock.mockResolvedValueOnce(json(200, signedInBody("access-1")));

    expect("locks" in navigator).toBe(false);
    expect(await auth.refreshSession()).toBe("access-1");
  });

  it("works without BroadcastChannel", async () => {
    vi.stubGlobal("BroadcastChannel", undefined);
    vi.resetModules();
    auth = await import("./auth");

    await signIn();

    expect(auth.getSession().status).toBe("signed-in");
  });
});

describe("other tabs", () => {
  it("follows a sign-in and a sign-out in another tab without echoing them", async () => {
    auth.subscribe(() => {});
    const shared = signedInBody("from-other-tab");

    channel().deliver({ type: "signed-in", access: accessOf(shared), isNewSession: false });
    expect(auth.getSession()).toEqual({ status: "signed-in", user: shared.user });
    expect(await auth.accessToken()).toBe("from-other-tab");

    channel().deliver({ type: "signed-out" });
    expect(auth.getSession().status).toBe("guest");
    expect(channel().posted).toEqual([]);
  });
});

describe("restoring the session on page load", () => {
  it("treats a browser that never signed in as a guest without calling the API", async () => {
    await auth.restoreSession();

    expect(auth.getSession().status).toBe("guest");
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("gets the session back from the cookie, once per page", async () => {
    localStorage.setItem("itsnearby.signedIn", "1");
    fetchMock.mockResolvedValueOnce(json(200, signedInBody("access-1")));

    await Promise.all([auth.restoreSession(), auth.restoreSession()]);

    expect(auth.getSession().status).toBe("signed-in");
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("waits for the answer to the page before, left while renewing (BUG-070)", async () => {
    vi.useFakeTimers({ toFake: ["Date", "setTimeout"] });
    localStorage.setItem("itsnearby.signedIn", "1");
    // The page is gone before its answer comes.
    fetchMock.mockReturnValueOnce(new Promise<Response>(() => {}));
    void auth.restoreSession();
    await vi.advanceTimersByTimeAsync(100);
    vi.resetModules();
    auth = await import("./auth");
    fetchMock.mockResolvedValueOnce(json(200, signedInBody("access-2")));

    const restoring = auth.restoreSession();
    await vi.advanceTimersByTimeAsync(2_800);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(auth.getSession().status).toBe("unknown");

    await vi.advanceTimersByTimeAsync(200);
    await restoring;
    expect(auth.getSession().status).toBe("signed-in");
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it("does nothing when the session is already known", async () => {
    await signIn();

    await auth.restoreSession();

    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("shows the guest view but keeps the hint when the API can't be reached", async () => {
    localStorage.setItem("itsnearby.signedIn", "1");
    fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));

    await auth.restoreSession();

    expect(auth.getSession().status).toBe("guest");
    expect(localStorage.getItem("itsnearby.signedIn")).toBe("1");
  });

  it("keeps a session another tab shared while the refresh failed", async () => {
    localStorage.setItem("itsnearby.signedIn", "1");
    auth.subscribe(() => {});
    fetchMock.mockImplementationOnce(async () => {
      const shared = accessOf(signedInBody("from-other-tab"));
      channel().deliver({ type: "signed-in", access: shared, isNewSession: false });
      throw new TypeError("Failed to fetch");
    });

    await auth.restoreSession();

    expect(auth.getSession().status).toBe("signed-in");
  });

  it("treats blocked storage as never signed in", async () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new DOMException("blocked", "SecurityError");
    });

    await auth.restoreSession();

    expect(auth.getSession().status).toBe("guest");
  });
});

describe("sign out (API-10.5)", () => {
  it("asks the API to end the session and expire the cookie, then signs out every tab", async () => {
    await signIn("access-1");
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }));

    await auth.signOut();

    expect(requestAt(1).url).toBe(`${API}/v1/auth/logout`);
    expect(requestAt(1).init.body).toBeUndefined();
    // No Content-Type without a body: logout would read an empty JSON body as a 400.
    expect(headersAt(1)).toEqual({ Authorization: "Bearer access-1" });
    expect(auth.getSession().status).toBe("guest");
    expect(channel().posted.slice(-2)).toEqual([
      { type: "signed-out" },
      { type: "sign-out-settled", note: null },
    ]);
  });

  it("with allDevices, ends every session of the account (DEC-060 item 6)", async () => {
    await signIn("access-1");
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }));

    await auth.signOut({ allDevices: true });

    expect(requestAt(1).url).toBe(`${API}/v1/auth/logout`);
    expect(requestAt(1).init.body).toBe(JSON.stringify({ allDevices: true }));
    expect(headersAt(1)).toEqual({
      Authorization: "Bearer access-1",
      "Content-Type": "application/json",
    });
    expect(auth.getSession().status).toBe("guest");
  });

  it("refreshes first when the access token has expired", async () => {
    await signIn("access-1", -MINUTE);
    fetchMock
      .mockResolvedValueOnce(json(200, signedInBody("access-2")))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));

    await auth.signOut();

    expect(requestAt(1).url).toBe(`${API}/v1/auth/token/refresh`);
    expect(headersAt(2)).toEqual({ Authorization: "Bearer access-2" });
  });

  it("signs out locally even when the API can't be reached", async () => {
    await signIn();
    fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));

    await auth.signOut();

    expect(auth.getSession().status).toBe("guest");
    expect(localStorage.getItem("itsnearby.signedIn")).toBeNull();
  });
});

describe("useSession", () => {
  it("re-renders when the session changes", async () => {
    const { result } = renderHook(() => auth.useSession());
    expect(result.current.status).toBe("unknown");

    await act(() => signIn());

    expect(result.current).toEqual({
      status: "signed-in",
      user: expect.objectContaining({ id: user.id }),
    });
  });

  it("renders as unknown on the server", () => {
    function Probe() {
      return createElement("span", null, auth.useSession().status);
    }

    expect(renderToString(createElement(Probe))).toContain("unknown");
  });
});
