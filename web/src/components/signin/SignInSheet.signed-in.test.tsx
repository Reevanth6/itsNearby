import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, type CallGuard, type Session } from "@/lib/auth";
import { closeDialogs, consents, openDialogs, signedIn } from "@/test/consents";
import { SignInLink } from "./SignInLink";
import { SignInSheetHost } from "./SignInSheet";

// BUG-038 (ADR-12, DEC-006): the API answers someone who is signed in as a guest while consents are
// missing, so "Sign in to call" is theirs to tap: the sheet asks for the terms, not their number.

vi.mock("next/navigation", () => ({ usePathname: () => "/en/b/ravi" }));
const loadPage = vi.hoisted(() => vi.fn());
vi.mock("@/lib/navigate", () => ({ loadPage }));
const auth = vi.hoisted(() => ({
  session: null as unknown,
  getWithSession: vi.fn(),
  sendWithSession: vi.fn(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
  getSession: () => auth.session,
  useSession: () => auth.session,
}));

const GUEST: Session = { status: "guest", user: null };
const page = () => (
  <SignInSheetHost locale="en">
    <SignInLink locale="en" returnTo="/en/b/ravi?action=call" title="Sign in to call Ravi">
      Call
    </SignInLink>
  </SignInSheetHost>
);
const terms = () => screen.queryByRole("dialog", { name: "Accept our terms to continue" });
const signIn = () => screen.queryByRole("dialog", { name: "Sign in to call Ravi" });
const click = (name: string) =>
  act(async () => void fireEvent.click(screen.getByRole("button", { name })));

async function tapCall() {
  const view = render(page());
  await act(async () => void fireEvent.click(screen.getByRole("link", { name: "Call" })));
  return view;
}

beforeEach(() => {
  openDialogs();
  loadPage.mockClear();
  auth.session = signedIn("u1");
  auth.getWithSession.mockReset().mockImplementation(async () => consents("TERMS"));
  auth.sendWithSession.mockReset().mockResolvedValue(new Response("{}"));
});
afterEach(() => {
  cleanup();
  closeDialogs();
});

describe("a tap on a sign-in link by someone who is signed in", () => {
  it("asks for the terms alone, then goes on with what was tapped", async () => {
    await tapCall();
    expect(terms()).toBeVisible();
    expect(screen.queryByLabelText("Mobile number")).toBeNull();

    fireEvent.click(screen.getByRole("checkbox", { name: /Terms of Use/ }));
    fireEvent.click(screen.getByRole("checkbox", { name: "I am 18 or older" }));
    await click("Continue");

    expect(auth.sendWithSession).toHaveBeenCalledOnce();
    expect(loadPage).toHaveBeenCalledExactlyOnceWith("/en/b/ravi?action=call");
  });

  it("goes straight on when nothing is missing", async () => {
    auth.getWithSession.mockResolvedValue(consents());

    await tapCall();

    expect(loadPage).toHaveBeenCalledExactlyOnceWith("/en/b/ravi?action=call");
    expect(screen.queryByRole("checkbox")).toBeNull();
  });

  it("asks when it can't tell", async () => {
    auth.getWithSession.mockRejectedValueOnce(new ApiError(0, "network", null));

    await tapCall();

    expect(screen.getByRole("checkbox", { name: /Terms of Use/ })).toBeVisible();
  });

  it("goes nowhere once it was closed", async () => {
    let answer: (response: Response) => void = () => undefined;
    auth.getWithSession.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await tapCall();
    expect(screen.getByRole("status")).toHaveTextContent("Loading…");

    await click("Close");
    await act(async () => answer(consents()));

    expect(loadPage).not.toHaveBeenCalled();
    expect((auth.getWithSession.mock.calls[0][1] as CallGuard).signal.aborted).toBe(true);
  });

  it("goes nowhere when it was closed while they were recorded", async () => {
    let answer: (response: Response) => void = () => undefined;
    auth.sendWithSession.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await tapCall();
    fireEvent.click(screen.getByRole("checkbox", { name: /Terms of Use/ }));
    fireEvent.click(screen.getByRole("checkbox", { name: "I am 18 or older" }));
    await click("Continue");

    await click("Close");
    await act(async () => answer(new Response("{}")));

    expect(loadPage).not.toHaveBeenCalled();
  });

  it("closes for someone under 18, who goes on browsing (LEG-02)", async () => {
    await tapCall();
    fireEvent.click(screen.getByRole("checkbox", { name: /Terms of Use/ }));
    await click("Continue");

    await click("Continue browsing");

    expect(terms()).toBeNull();
    expect(loadPage).not.toHaveBeenCalled();
  });

  it("asks for the number when their session ends meanwhile", async () => {
    const { rerender } = await tapCall();

    auth.session = GUEST;
    rerender(page());

    expect(signIn()).toBeVisible();
    expect(screen.getByLabelText("Mobile number")).toBeVisible();
    // Signed in again in this sheet: its own steps go on to the end.
    auth.session = signedIn("u1");
    rerender(page());
    expect(screen.getByLabelText("Mobile number")).toBeVisible();
  });
});
