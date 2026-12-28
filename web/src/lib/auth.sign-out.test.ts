import { act, renderHook } from "@testing-library/react";
import { createElement } from "react";
import { renderToString } from "react-dom/server";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  api,
  auth,
  calls,
  channel,
  done,
  HINT,
  later,
  loadPage,
  LOGOUT,
  NOTE,
  noted,
  notes,
  REFRESH,
  refused,
  settled,
  signedIn,
  signIn,
  status,
  told,
  type Answer,
} from "./sign-out-test-kit";

// API-10.5, DEC-097: a sign-out the API hasn't confirmed. Page script can't remove the refresh
// cookie, so the browser keeps a note, never uses the session again, and asks until it has ended.

describe("a sign-out the API confirms", () => {
  it("leaves no note, and nothing to tell", async () => {
    await signIn();
    api([LOGOUT, done()]);

    await auth.signOut();

    expect(calls).toEqual([`${LOGOUT} old`]);
    expect(noted()).toBeNull();
    expect(told()).toBeNull();
  });

  // `AccountMenu` looks for the guest's "Sign in" as soon as `signOut` returns (BUG-063).
  it("is noted, and signs every tab out, before the API answers", async () => {
    await signIn();
    const logout = later();
    api([LOGOUT, logout.answer]);

    const signingOut = auth.signOut({ allDevices: true });

    expect(noted()).toBe("all");
    expect(status()).toBe("guest");
    expect(channel.posted).toEqual([{ type: "signed-out" }]);
    expect(told()).toBeNull(); // nothing is wrong yet
    logout.give(done());
    await signingOut;
    expect(calls).toEqual([`${LOGOUT} old {"allDevices":true}`]);
    expect(noted()).toBeNull();
    expect(channel.posted.at(-1)).toEqual({ type: "sign-out-settled", note: null });
  });

  it("asks with a new token when the API no longer takes the one held", async () => {
    await signIn();
    api([LOGOUT, refused(401)], [REFRESH, signedIn("new")], [LOGOUT, done()]);

    await auth.signOut();

    expect(calls).toEqual([`${LOGOUT} old`, `${REFRESH} cookie`, `${LOGOUT} new`]);
    expect(noted()).toBeNull();
  });

  it("has nothing left to end when the cookie opens no session", async () => {
    await signIn();
    api([LOGOUT, refused(401)], [REFRESH, refused(401)]);

    await auth.signOut();

    expect(noted()).toBeNull();
    expect(told()).toBeNull();
  });
});

describe("a sign-out the API doesn't confirm", () => {
  it.each<[string, [string, Answer][]]>([
    ["can't be reached", [[LOGOUT, "unreachable"]]],
    ["has had too many calls from here", [[LOGOUT, refused(429)]]],
    ["fails", [[LOGOUT, refused(503)]]],
    [
      "refuses even a new token",
      [
        [LOGOUT, refused(401)],
        [REFRESH, signedIn("new")],
        [LOGOUT, refused(401)],
      ],
    ],
  ])("is kept and told when the API %s", async (_why, script) => {
    await signIn();
    api(...script);

    await auth.signOut();

    expect(noted()).toBe("this");
    expect(told()).toBe("this");
    expect(status()).toBe("guest");
    expect(channel.posted).toEqual([{ type: "signed-out" }]);
  });

  it("is asked again with the token still held, and then no longer told", async () => {
    await signIn();
    api([LOGOUT, "unreachable"]);
    await auth.signOut();
    const { result } = renderHook(() => notes.useSignOutNote());
    expect(result.current).toBe("this");

    api([LOGOUT, done()]);
    await act(() => auth.finishSignOut());

    expect(calls).toEqual([`${LOGOUT} old`, `${LOGOUT} old`]);
    expect(result.current).toBeNull();
  });

  it("keeps a token it had to ask for, so the cookie is used once for one sign-out", async () => {
    localStorage.setItem(NOTE, "all");
    api([REFRESH, signedIn("new")], [LOGOUT, "unreachable"], [LOGOUT, done()]);

    await auth.finishSignOut();
    await auth.finishSignOut();

    const end = `${LOGOUT} new {"allDevices":true}`;
    expect(calls).toEqual([`${REFRESH} cookie`, end, end]);
    expect(told()).toBeNull();
  });

  it("asks for a new token once the one held has expired", async () => {
    await signIn();
    api([LOGOUT, "unreachable"]);
    await auth.signOut();
    vi.spyOn(Date, "now").mockReturnValue(Date.now() + 16 * 60_000);

    api([REFRESH, signedIn("new")], [LOGOUT, done()]);
    await auth.finishSignOut();

    expect(calls.slice(1)).toEqual([`${REFRESH} cookie`, `${LOGOUT} new`]);
  });

  it("never gives the session back: not for a call, nor to a page that loads", async () => {
    await signIn();
    api([LOGOUT, "unreachable"]);
    await auth.signOut();
    channel.posted.length = 0;

    expect(await auth.accessToken()).toBeNull();
    expect(await auth.accessToken()).toBeNull();
    await settled();
    expect(calls).toHaveLength(1); // a guest's calls ask nothing, nor wake the other tabs
    expect(channel.posted).toEqual([]);

    await loadPage();
    api([REFRESH, "unreachable"]);
    await auth.restoreSession();
    expect(status()).toBe("guest");
    expect(told()).toBe("this");
  });

  it("ends at the next page load, before anything else, while the page shows a guest", async () => {
    localStorage.setItem(NOTE, "all");
    localStorage.setItem(HINT, "1"); // the page was closed before the answer
    const refresh = later();
    api([REFRESH, refresh.answer], [LOGOUT, done()]);

    const restoring = auth.restoreSession();
    expect(status()).toBe("guest");
    expect(localStorage.getItem(HINT)).toBeNull();
    refresh.give(signedIn("new"));
    await restoring;

    expect(calls).toEqual([`${REFRESH} cookie`, `${LOGOUT} new {"allDevices":true}`]);
    expect(status()).toBe("guest");
    expect(noted()).toBeNull();
  });

  it("asks the API nothing when there is none, and stops telling of one", async () => {
    localStorage.setItem(NOTE, "this");
    api([REFRESH, "unreachable"]);
    await auth.finishSignOut();
    expect(told()).toBe("this");
    calls.length = 0;

    localStorage.removeItem(NOTE); // finished in a tab this one didn't hear
    await auth.finishSignOut();

    expect(calls).toEqual([]);
    expect(told()).toBeNull();
  });
});

describe("a sign-out while the token is being renewed (BUG-063, S-6)", () => {
  it("ends the session the renewal made, as the one before it is over already", async () => {
    await signIn();
    const refresh = later();
    api([REFRESH, refresh.answer], [LOGOUT, done()]);
    const renewing = auth.refreshSession();
    await vi.waitFor(() => expect(calls).toHaveLength(1));

    const signingOut = auth.signOut();
    refresh.give(signedIn("renewed"));

    expect(await renewing).toBeNull();
    await signingOut;
    expect(calls).toEqual([`${REFRESH} cookie`, `${LOGOUT} renewed`]);
    expect(status()).toBe("guest");
  });
});

describe("a page the browser shows again as it was left (BUG-063, S-1)", () => {
  const reload = vi.fn();
  const comeBack = (persisted: boolean) =>
    act(() => window.dispatchEvent(new PageTransitionEvent("pageshow", { persisted })));

  beforeEach(() => {
    reload.mockReset();
    vi.doMock("@/lib/navigate", () => ({ loadPage: reload }));
    return loadPage();
  });
  afterEach(() => vi.doUnmock("@/lib/navigate"));

  it("lets go of the person at once, and is loaded anew", async () => {
    await signIn();
    const session = renderHook(() => auth.useSession());
    window.history.replaceState(null, "", "/admin/reports?view=closed");

    comeBack(true);

    expect(session.result.current).toEqual({ status: "unknown", user: null });
    expect(reload).toHaveBeenCalledExactlyOnceWith("/admin/reports?view=closed");
  });

  it("stays as it is for a guest, and when it was simply loaded", async () => {
    const session = renderHook(() => auth.useSession());
    comeBack(true); // before the session is known
    await signIn();
    comeBack(false);
    expect(session.result.current.status).toBe("signed-in");
    api([LOGOUT, done()]);
    await act(() => auth.signOut());

    comeBack(true);

    expect(session.result.current.status).toBe("guest");
    expect(reload).not.toHaveBeenCalled();
  });
});

describe("a page made on the server", () => {
  it("tells of none, whatever this browser has noted", async () => {
    localStorage.setItem(NOTE, "this");
    api([REFRESH, "unreachable"]);
    await auth.finishSignOut();
    expect(told()).toBe("this");

    const Told = () => createElement("p", null, notes.useSignOutNote() ?? "none");

    expect(renderToString(createElement(Told))).toBe("<p>none</p>");
  });
});

describe("a sign-out of all devices", () => {
  it("doesn't count as done when only this browser's session is known to be over", async () => {
    await signIn();
    api([LOGOUT, refused(401)], [REFRESH, refused(401)]);

    await auth.signOut({ allDevices: true });

    expect(noted()).toBe("others");
    expect(told()).toBe("others");
    expect(channel.posted.at(-1)).toEqual({ type: "sign-out-settled", note: "others" });

    await loadPage(); // told until it is read, with nothing left to ask
    await auth.restoreSession();
    expect(told()).toBe("others");
    act(() => notes.dismissSignOutNote());
    expect(told()).toBeNull();
    expect(noted()).toBeNull();
  });

  it("chosen again after that, begins anew, and the old words' OK ends nothing", async () => {
    localStorage.setItem(NOTE, "others");
    await signIn();
    expect(told()).toBe("others");
    const logout = later();
    api([LOGOUT, logout.answer]);

    const signingOut = auth.signOut({ allDevices: true });
    expect(told()).toBeNull();
    act(() => notes.dismissSignOutNote()); // in a tab that still showed them
    expect(noted()).toBe("all");

    logout.give("unreachable");
    await signingOut;
    expect(told()).toBe("all");
  });

  it("isn't replaced by a smaller one made while it waits", async () => {
    await signIn();
    api([LOGOUT, "unreachable"], [LOGOUT, done()]);
    await auth.signOut({ allDevices: true });

    await auth.signOut();

    expect(calls.at(-1)).toBe(`${LOGOUT} old {"allDevices":true}`);
    expect(noted()).toBeNull();
  });

  it("asked while a smaller one is answered, isn't taken as done with it", async () => {
    await signIn();
    const logout = later();
    api([LOGOUT, logout.answer]);
    const signingOut = auth.signOut();
    await settled(); // the API has been asked

    localStorage.setItem(NOTE, "all"); // in a tab that hadn't heard yet
    logout.give(done());
    await signingOut;

    expect(told()).toBe("others");
  });
});
