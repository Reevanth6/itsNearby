import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import type { SignOutNote } from "@/lib/sign-out-note";
import { SignOutNotice } from "./SignOutNotice";

// DEC-097: what the person is told of a sign-out the server hasn't confirmed.

const auth = vi.hoisted(() => ({
  useSession: vi.fn<() => Session>(),
  finishSignOut: vi.fn<() => Promise<void>>(),
}));
vi.mock("@/lib/auth", () => auth);
const notes = vi.hoisted(() => ({
  useSignOutNote: vi.fn<() => SignOutNote | null>(),
  dismissSignOutNote: vi.fn(),
}));
vi.mock("@/lib/sign-out-note", () => notes);

const THIS = /^You're signed out on this page, but .* If other people use this device, try again/;
const ALL = /^You're signed out on this page, but .* other phones and browsers may still be signed/;
const OTHERS =
  /^“Sign out of all devices” was chosen here, but .* If that was you, choose it again/;
const FAILED = "That didn't work. Check your connection, or try again in a minute.";
const user = { id: "u1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" };

beforeEach(() => {
  vi.useFakeTimers();
  auth.useSession.mockReturnValue({ status: "guest", user: null });
  auth.finishSignOut.mockReset().mockResolvedValue(undefined);
  notes.useSignOutNote.mockReturnValue("this");
  notes.dismissSignOutNote.mockReset();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

const page = () => (
  <>
    <input aria-label="Search" />
    <SignOutNotice locale="en" />
  </>
);
const again = () => screen.getByRole("button", { name: "Try again" });
const pass = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

/** What the note says from now on, and the page drawn again. */
function become(note: SignOutNote | null, rerender: (ui: React.ReactNode) => void): void {
  notes.useSignOutNote.mockReturnValue(note);
  rerender(page());
}

describe("a sign-out the server hasn't confirmed", () => {
  it.each<[SignOutNote, RegExp]>([
    ["this", THIS],
    ["all", ALL],
  ])("of '%s' says what may still be open, with a way to try again", (note, text) => {
    notes.useSignOutNote.mockReturnValue(note);

    render(page());

    expect(screen.getByRole("alert")).toHaveTextContent(text);
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(again()).toBeEnabled();
    expect(document.body).toHaveFocus(); // a page that loads with it keeps its start
  });

  it("says nothing until the session is known, nor when there is none", () => {
    auth.useSession.mockReturnValue({ status: "unknown", user: null });
    const { rerender } = render(page());
    expect(screen.queryByRole("alert")).toBeNull();

    auth.useSession.mockReturnValue({ status: "guest", user: null });
    become(null, rerender);

    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("is asked again on the button, once at a time, and says when that failed", async () => {
    render(page());

    fireEvent.click(again());
    fireEvent.click(again());

    expect(auth.finishSignOut).toHaveBeenCalledOnce();
    expect(again()).toHaveAttribute("aria-disabled", "true");
    expect(screen.getByRole("status")).toHaveTextContent("Trying again…");
    // Offline the answer is there at once: the try still lasts long enough to be noticed.
    await pass(599);
    expect(screen.getByRole("status")).toHaveTextContent("Trying again…");
    await pass(1);
    expect(again()).toHaveAttribute("aria-disabled", "false");
    expect(screen.getByRole("status")).toHaveTextContent(FAILED);
    expect(screen.getByRole("alert")).toHaveTextContent(THIS);
  });

  it("waits for an answer that takes longer", async () => {
    let answer!: () => void;
    auth.finishSignOut.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    render(page());
    fireEvent.click(again());

    await pass(5_000);
    expect(screen.getByRole("status")).toHaveTextContent("Trying again…");
    await act(async () => answer());

    expect(screen.getByRole("status")).toHaveTextContent(FAILED);
  });

  it("leaves no timer behind when a sign-in takes the message away", () => {
    const { rerender } = render(page());
    fireEvent.click(again());
    expect(vi.getTimerCount()).toBe(1);

    auth.useSession.mockReturnValue({ status: "signed-in", user });
    become(null, rerender);

    expect(vi.getTimerCount()).toBe(0);
  });

  it("is asked again when the connection returns, and no more once finished", () => {
    const { rerender } = render(page());

    window.dispatchEvent(new Event("online"));
    expect(auth.finishSignOut).toHaveBeenCalledOnce();

    become(null, rerender);
    window.dispatchEvent(new Event("online"));
    expect(auth.finishSignOut).toHaveBeenCalledOnce();
  });
});

describe("a sign-out that is finished after all", () => {
  it.each<[SignOutNote, string]>([
    ["this", "Done. You're signed out."],
    ["all", "Done. You're signed out on all your devices."],
  ])("of '%s' is said, also when nobody asked again", (note, text) => {
    const { rerender } = render(page());
    become(note, rerender);

    become(null, rerender);

    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.getByRole("status")).toHaveTextContent(text);
  });

  it("takes the focus of the button that went", () => {
    const { rerender } = render(page());
    again().focus();

    become(null, rerender);

    expect(screen.getByRole("status")).toHaveFocus();
  });

  it("moves no focus for a person who only reads the page", () => {
    const { rerender } = render(page());
    again().focus();
    again().blur();

    become(null, rerender);

    expect(document.body).toHaveFocus();
  });

  it("leaves the focus where the person is", () => {
    const { rerender } = render(page());
    screen.getByRole("textbox").focus();

    become(null, rerender);

    expect(screen.getByRole("textbox")).toHaveFocus();
  });

  it("says nothing more after a sign-in, nor of an earlier try at the next sign-out", async () => {
    const { rerender } = render(page());
    fireEvent.click(again());
    await pass(600);
    expect(screen.getByRole("status")).toHaveTextContent(FAILED);

    auth.useSession.mockReturnValue({ status: "signed-in", user });
    become(null, rerender);
    expect(screen.queryByRole("status")).toBeNull();

    auth.useSession.mockReturnValue({ status: "guest", user: null });
    become("this", rerender);
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
  });
});

describe("other devices nobody could confirm", () => {
  it.each<[string, Session]>([
    ["a guest", { status: "guest", user: null }],
    ["someone signed in", { status: "signed-in", user }],
  ])("are told to %s, until it is read", (_who, session) => {
    auth.useSession.mockReturnValue(session);
    notes.useSignOutNote.mockReturnValue("others");
    const { rerender } = render(page());
    expect(screen.getByRole("alert")).toHaveTextContent(OTHERS);
    expect(document.body).toHaveFocus();

    fireEvent.click(screen.getByRole("button", { name: "OK" }));

    expect(notes.dismissSignOutNote).toHaveBeenCalledOnce();
    become(null, rerender);
    expect(screen.queryByRole("status")).toBeNull(); // not "Done": nobody knows
  });

  it("are told in place of the button, with the focus on the words", () => {
    const { rerender } = render(page());
    become("all", rerender);
    again().focus();

    become("others", rerender);

    expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
    expect(screen.getByRole("alert")).toHaveFocus();
  });
});
