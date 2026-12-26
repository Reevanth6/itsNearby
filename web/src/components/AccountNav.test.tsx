import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import { AccountNav } from "./AccountNav";

const auth = vi.hoisted(() => ({
  useSession: vi.fn<() => Session>(),
  restoreSession: vi.fn(),
  signOut: vi.fn(),
}));
vi.mock("@/lib/auth", () => auth);

const user = { id: "u1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" };

beforeEach(() => {
  auth.restoreSession.mockResolvedValue(undefined);
  auth.signOut.mockResolvedValue(undefined);
  // jsdom has the element but not its modal behaviour: stand in for the browser's.
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
});

afterEach(() => {
  cleanup();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
});

describe("header account link (ST-013)", () => {
  it("shows nothing until the session is known, so a signed-in user sees no Sign in flash", () => {
    auth.useSession.mockReturnValue({ status: "unknown", user: null });

    const { container } = render(<AccountNav locale="en" returnTo="/en" />);

    expect(container).toBeEmptyDOMElement();
  });

  it("offers a guest sign-in, coming back to this page", () => {
    auth.useSession.mockReturnValue({ status: "guest", user: null });

    render(<AccountNav locale="kn" returnTo="/kn/search?q=plumber" />);

    expect(screen.getByRole("link", { name: "ಸೈನ್ ಇನ್" })).toHaveAttribute(
      "href",
      "/kn/signin?returnTo=%2Fkn%2Fsearch%3Fq%3Dplumber",
    );
  });

  it("restores a previous session when the page loads", () => {
    auth.useSession.mockReturnValue({ status: "unknown", user: null });

    render(<AccountNav locale="en" returnTo="/en" />);

    expect(auth.restoreSession).toHaveBeenCalledOnce();
  });

  it("signs out a signed-in user", () => {
    auth.useSession.mockReturnValue({ status: "signed-in", user });
    render(<AccountNav locale="en" returnTo="/en" />);
    fireEvent.click(screen.getByRole("button", { name: "Account" }));

    fireEvent.click(screen.getByRole("button", { name: "Sign out" }));

    expect(auth.signOut).toHaveBeenCalledOnce();
    expect(auth.signOut).toHaveBeenCalledWith();
    expect(screen.queryByRole("link", { name: "Sign in" })).not.toBeInTheDocument();
  });
});

describe("Sign out of all devices (DEC-060 item 6)", () => {
  function openConfirm() {
    auth.useSession.mockReturnValue({ status: "signed-in", user });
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
    auth.useSession.mockReturnValue({ status: "signed-in", user });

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
    auth.useSession.mockReturnValue({ status: "signed-in", user });
    render(
      <>
        <AccountNav locale="en" returnTo="/en" />
        <button>elsewhere</button>
      </>,
    );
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
