import { describe, expect, it, vi } from "vitest";
import {
  api,
  auth,
  calls,
  channel,
  done,
  hear,
  HINT,
  holdLock,
  later,
  LOGOUT,
  NOTE,
  noted,
  REFRESH,
  refused,
  session,
  settled,
  signedIn,
  signIn,
  status,
  told,
  VERIFY,
} from "./sign-out-test-kit";

// API-10.5, DEC-097: a sign-out that waits, seen from the next sign-in, the browser's other tabs,
// and a browser that keeps nothing.

describe("signing in while a sign-out waits", () => {
  it("ends the old session first, so its late answer can't end the new one", async () => {
    localStorage.setItem(NOTE, "this");
    api([REFRESH, signedIn("old")], [LOGOUT, done()], [VERIFY, signedIn("next")]);

    await auth.verifyCode("challenge-1", "123456");

    expect(calls).toEqual([`${REFRESH} cookie`, `${LOGOUT} old`, `${VERIFY} cookie`]);
    expect(status()).toBe("signed-in");
  });

  it("puts the new session in the old one's place when that couldn't be ended", async () => {
    localStorage.setItem(NOTE, "this");
    api([REFRESH, "unreachable"], [VERIFY, signedIn("next")]);

    await auth.verifyCode("challenge-1", "123456");

    expect(status()).toBe("signed-in");
    expect(noted()).toBeNull();
    expect(told()).toBeNull();
  });

  it("still tells of the other devices, and uses the new session", async () => {
    localStorage.setItem(NOTE, "all");
    api([REFRESH, refused(429)], [VERIFY, signedIn("next")]);

    await auth.verifyCode("challenge-1", "123456");

    expect(told()).toBe("others");
    expect(await auth.accessToken()).toBe("next");

    api([LOGOUT, done()]); // chosen again, and confirmed
    await auth.signOut({ allDevices: true });
    expect(calls.at(-1)).toBe(`${LOGOUT} next {"allDevices":true}`);
    expect(told()).toBeNull();
  });

  it("keeps the note when the code is wrong", async () => {
    localStorage.setItem(NOTE, "this");
    api([REFRESH, "unreachable"], [VERIFY, refused(400)]);

    await expect(auth.verifyCode("challenge-1", "000000")).rejects.toMatchObject({ status: 400 });

    expect(noted()).toBe("this");
  });

  it("waits for its turn with the cookie", async () => {
    const lock = holdLock();
    api([VERIFY, signedIn("next")]);

    const signingIn = auth.verifyCode("challenge-1", "123456");
    await settled();
    expect(calls).toEqual([]);

    lock.release();
    await signingIn;
    expect(status()).toBe("signed-in");
  });

  it("leaves a session alone that began while this tab waited for its turn", async () => {
    const lock = holdLock();
    localStorage.setItem(NOTE, "this");
    auth.subscribe(() => undefined);

    const finishing = auth.finishSignOut();
    // Another tab finished the sign-out, and someone signed in there.
    localStorage.removeItem(NOTE);
    hear({ type: "signed-in", access: session("theirs"), isNewSession: true });
    lock.release();
    await finishing;

    expect(status()).toBe("signed-in");
    expect(calls).toEqual([]);
  });
});

describe("the other tabs", () => {
  it("are signed out with it, and go on with it when its own tab was closed", async () => {
    await signIn("mine");
    localStorage.setItem(NOTE, "this");
    api([LOGOUT, done()]);

    hear({ type: "signed-out" });

    expect(status()).toBe("guest");
    await vi.waitFor(() => expect(noted()).toBeNull());
    expect(calls).toEqual([`${LOGOUT} mine`]);
  });

  it("ask nothing when it is finished, and stop telling of it", async () => {
    auth.subscribe(() => undefined);
    localStorage.setItem(NOTE, "this");
    api([REFRESH, "unreachable"]);
    await auth.restoreSession();
    expect(told()).toBe("this");
    calls.length = 0;

    // This tab may still read the old note from the shared storage: the message says how it is.
    hear({ type: "sign-out-settled", note: null });

    expect(told()).toBeNull();
    expect(calls).toEqual([]);
  });

  it("don't take up a session renewed before the sign-out they know of, but end it", async () => {
    await signIn("before");
    localStorage.setItem(NOTE, "all");
    hear({ type: "signed-in", access: session("renewed"), isNewSession: false });
    expect(status()).toBe("signed-in"); // as "signed-out" is still to come
    api([LOGOUT, done()]);

    hear({ type: "signed-out" });

    await vi.waitFor(() => expect(noted()).toBeNull());
    expect(calls).toEqual([`${LOGOUT} before {"allDevices":true}`]);
  });

  it("end the last person's session, not one whose sign-out failed here before", async () => {
    await signIn("first");
    api([LOGOUT, "unreachable"]);
    await auth.signOut();
    calls.length = 0;
    // Asleep meanwhile, this tab hears it all at once: another signed in, then out of all devices.
    localStorage.setItem(NOTE, "all");
    hear({ type: "signed-in", access: session("second"), isNewSession: false });
    api([LOGOUT, done()]);

    hear({ type: "signed-out" });

    await vi.waitFor(() => expect(noted()).toBeNull());
    expect(calls).toEqual([`${LOGOUT} second {"allDevices":true}`]);
  });

  it("hear whether a session is new or only renewed", async () => {
    await signIn("mine");
    vi.spyOn(Date, "now").mockReturnValue(Date.now() + 16 * 60_000);
    api([REFRESH, signedIn("renewed")]);

    await auth.accessToken();

    expect(channel.posted).toMatchObject([{ type: "signed-in", isNewSession: false }]);
  });

  it("take up a new session, though they may still read the old note", async () => {
    auth.subscribe(() => undefined);
    localStorage.setItem(NOTE, "this");

    hear({ type: "signed-in", access: session("next"), isNewSession: true });

    expect(status()).toBe("signed-in");
  });

  it("that heard nothing find the note when their token runs out, and finish it", async () => {
    await signIn("mine");
    localStorage.setItem(NOTE, "this");
    vi.spyOn(Date, "now").mockReturnValue(Date.now() + 16 * 60_000);
    api([REFRESH, signedIn("new")], [LOGOUT, done()]);

    expect(await auth.accessToken()).toBeNull();

    expect(status()).toBe("guest");
    await vi.waitFor(() => expect(noted()).toBeNull());
    expect(calls).toEqual([`${REFRESH} cookie`, `${LOGOUT} new`]);
  });

  it("don't take up a session renewed while the person signed out", async () => {
    localStorage.setItem(HINT, "1");
    const refresh = later();
    api([REFRESH, refresh.answer], [LOGOUT, done()]);
    const restoring = auth.restoreSession();
    await settled();

    localStorage.setItem(NOTE, "this");
    refresh.give(signedIn("new"));
    await restoring;

    expect(status()).toBe("guest");
    await vi.waitFor(() => expect(noted()).toBeNull());
    // The renewed session is the one that is live, so it is the one ended (BUG-063, S-6).
    expect(calls).toEqual([`${REFRESH} cookie`, `${LOGOUT} new`]);
  });
});

describe("a browser that keeps nothing", () => {
  const refuse = (...methods: ("getItem" | "setItem" | "removeItem")[]) =>
    methods.map((method) =>
      vi.spyOn(Storage.prototype, method).mockImplementation(() => {
        throw new DOMException("refused", "QuotaExceededError");
      }),
    );

  it.each<[string, ("getItem" | "setItem" | "removeItem")[]]>([
    ["is full", ["setItem"]],
    ["is blocked", ["getItem", "setItem", "removeItem"]],
  ])("as its storage %s, still signs out, and never gives the session back", async (_why, m) => {
    await signIn();
    refuse(...m);
    api([LOGOUT, "unreachable"]);

    await auth.signOut();

    expect(calls).toEqual([`${LOGOUT} old`]);
    expect(status()).toBe("guest");
    expect(told()).toBe("this");
    expect(await auth.accessToken()).toBeNull();

    api([LOGOUT, done()]);
    await auth.finishSignOut();
    expect(told()).toBeNull();
  });

  it("doesn't end a session that began in another tab since", async () => {
    await signIn();
    refuse("setItem");
    api([LOGOUT, "unreachable"]);
    await auth.signOut();

    hear({ type: "signed-in", access: session("theirs"), isNewSession: true });

    expect(await auth.accessToken()).toBe("theirs");
    vi.spyOn(Date, "now").mockReturnValue(Date.now() + 16 * 60_000);
    api([REFRESH, signedIn("renewed")]);
    expect(await auth.accessToken()).toBe("renewed");
  });

  it("signs in and out where the browser refuses its lock too", async () => {
    const locks = { request: () => Promise.reject(new DOMException("denied", "SecurityError")) };
    Object.defineProperty(navigator, "locks", { value: locks, configurable: true });
    await signIn();
    expect(status()).toBe("signed-in");
    api([LOGOUT, done()]);

    await auth.signOut();

    expect(calls).toEqual([`${LOGOUT} old`]);
    expect(told()).toBeNull();
  });
});
