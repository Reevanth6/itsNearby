import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { closeDialogs, openDialogs, signedIn } from "@/test/consents";
import { auth, GUEST, startAs, UNKNOWN } from "@/test/session-store";
import { AccountNav } from "./AccountNav";

vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

beforeEach(openDialogs);
afterEach(() => {
  cleanup();
  closeDialogs();
});

describe("header account link (ST-013)", () => {
  it("keeps its place until the session is known, and shows no Sign in flash (BUG-075)", () => {
    startAs(UNKNOWN);

    render(<AccountNav locale="en" returnTo="/en" />);

    expect(screen.queryByRole("link")).toBeNull();
    const place = screen.getByText("Sign in");
    expect(place).toHaveClass("sign-in", "account-wait");
    expect(place).toHaveAttribute("aria-hidden", "true");
  });

  it("offers a guest sign-in, coming back to this page", () => {
    startAs(GUEST);

    render(<AccountNav locale="kn" returnTo="/kn/search?q=plumber" />);

    expect(screen.getByRole("link", { name: "ಸೈನ್ ಇನ್" })).toHaveAttribute(
      "href",
      "/kn/signin?returnTo=%2Fkn%2Fsearch%3Fq%3Dplumber",
    );
  });

  it("restores a previous session when the page loads", () => {
    startAs(UNKNOWN);

    render(<AccountNav locale="en" returnTo="/en" />);

    expect(auth.restoreSession).toHaveBeenCalledOnce();
  });

  it("signs out a signed-in user, and gives the keyboard to Sign in", () => {
    startAs(signedIn("u1"));
    render(<AccountNav locale="en" returnTo="/en" />);
    fireEvent.click(screen.getByRole("button", { name: "Account" }));

    fireEvent.click(screen.getByRole("button", { name: "Sign out" }));

    expect(auth.signOut).toHaveBeenCalledOnce();
    expect(auth.signOut).toHaveBeenCalledWith();
    // The button that had the keyboard is gone (BUG-063).
    expect(screen.queryByRole("button", { name: "Account" })).toBeNull();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveFocus();
  });
});

describe("Sign out of all devices (DEC-060 item 6)", () => {
  function openConfirm() {
    startAs(signedIn("u1"));
    render(<AccountNav locale="en" returnTo="/en" />);
    fireEvent.click(screen.getByRole("button", { name: "Account" }));
    fireEvent.click(screen.getByRole("button", { name: "Sign out of all devices" }));
  }

  it("asks first, with Cancel focused, and Cancel signs nobody out", () => {
    openConfirm();

    expect(screen.getByRole("heading", { name: "Sign out of all devices?" })).toBeInTheDocument();
    const cancel = screen.getByRole("button", { name: "Cancel" });
    expect(cancel).toHaveFocus();
    fireEvent.click(cancel);

    expect(auth.signOut).not.toHaveBeenCalled();
    expect(screen.queryByRole("heading", { name: "Sign out of all devices?" })).toBeNull();
    expect(screen.getByRole("button", { name: "Account" })).toHaveFocus();
  });

  it("confirmed, it ends every session of the account", async () => {
    openConfirm();

    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Sign out everywhere" }));
    });

    expect(auth.signOut).toHaveBeenCalledExactlyOnceWith({ allDevices: true });
    expect(screen.queryByRole("heading", { name: "Sign out of all devices?" })).toBeNull();
  });

  it("is offered in Kannada pages too", () => {
    startAs(signedIn("u1"));

    render(<AccountNav locale="kn" returnTo="/kn" />);
    fireEvent.click(screen.getByRole("button", { name: "ಖಾತೆ" }));

    expect(screen.getByRole("button", { name: "ಸೈನ್ ಔಟ್" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Sign out of all devices" })).toBeInTheDocument();
  });
});

describe("the Account menu (ST-097d)", () => {
  const account = () => screen.getByRole("button", { name: "Account" });
  const signOut = () => screen.queryByRole("button", { name: "Sign out" });

  beforeEach(() => {
    startAs(signedIn("u1"));
    render(
      <>
        <AccountNav locale="en" returnTo="/en" />
        <button>elsewhere</button>
      </>,
    );
  });

  it("says who is signed in, once opened, and not of the customer's site itself", () => {
    expect(screen.getByText("Signed in as +91******0001")).not.toBeVisible();

    fireEvent.click(account());

    expect(screen.getByText("Signed in as +91******0001")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Back to customer site" })).toBeNull();
  });

  it("leads to the person's data (ST-115)", () => {
    fireEvent.click(account());

    const link = screen.getByRole("link", { name: "Your data" });
    expect(link).toHaveAttribute("href", "/en/account");
    fireEvent.click(link);
    expect(account()).toHaveAttribute("aria-expanded", "false");
  });

  it("shows its choices with a tap and hides them with the next", () => {
    expect(signOut()).toBeNull();
    expect(account()).toHaveAttribute("aria-expanded", "false");

    fireEvent.click(account());
    expect(signOut()).toBeVisible();
    expect(account()).toHaveAttribute("aria-expanded", "true");

    fireEvent.click(account());
    expect(signOut()).toBeNull();
  });

  it("hides them with Esc, the focus back on its button; no other key does", () => {
    fireEvent.click(account());
    signOut()!.focus();

    fireEvent.keyDown(signOut()!, { key: "a" });
    expect(signOut()).toBeVisible();
    fireEvent.keyDown(signOut()!, { key: "Escape" });

    expect(signOut()).toBeNull();
    expect(account()).toHaveFocus();
  });

  it("hides them when the focus leaves, not while it moves among them", () => {
    fireEvent.click(account());

    fireEvent.blur(account(), { relatedTarget: signOut() });
    expect(signOut()).toBeVisible();
    fireEvent.blur(signOut()!, {
      relatedTarget: screen.getByRole("button", { name: "elsewhere" }),
    });

    expect(signOut()).toBeNull();
  });
});
