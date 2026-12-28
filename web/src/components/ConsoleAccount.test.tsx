import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { closeDialogs, openDialogs, signedIn } from "@/test/consents";
import { auth, GUEST, startAs, UNKNOWN } from "@/test/session-store";
import { ConsoleAccount } from "./ConsoleAccount";

// BUG-063: the account in the corner of an owner's or a staff member's page.
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

const open = () => fireEvent.click(screen.getByRole("button", { name: "Account" }));
const press = (name: string) => fireEvent.click(screen.getByRole("button", { name }));

beforeEach(openDialogs);
afterEach(() => {
  cleanup();
  closeDialogs();
});

describe("the consoles' account corner (BUG-063)", () => {
  it("offers nothing until the session is known, but keeps its place, and asks for it", () => {
    startAs(UNKNOWN);

    render(<ConsoleAccount locale="en" />);

    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.queryByRole("link")).toBeNull();
    expect(screen.getByText("Account")).toHaveClass("account-wait");
    expect(screen.getByText("Account")).toBeDisabled();
    expect(auth.restoreSession).toHaveBeenCalledOnce();
  });

  it("gives a guest the way back to the customer's site, in the page's language", () => {
    startAs(GUEST);

    render(<ConsoleAccount locale="kn" />);

    expect(screen.getByRole("link", { name: "Back to customer site" })).toHaveAttribute(
      "href",
      "/kn",
    );
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("says who is signed in, and leads to their data and to the customer's site", () => {
    startAs(signedIn("owner-1"));
    render(<ConsoleAccount locale="en" />);
    expect(screen.getByText("Signed in as +91******0001")).not.toBeVisible();

    open();

    expect(screen.getByRole("group", { name: "Signed in as +91******0001" })).toBeVisible();
    expect(screen.getByText("Signed in as +91******0001")).toBeVisible();
    expect(screen.getByRole("link", { name: "Your data" })).toHaveAttribute("href", "/en/account");
    expect(screen.getByRole("link", { name: "Back to customer site" })).toHaveAttribute(
      "href",
      "/en",
    );
  });

  it("asks what the page asks before either sign-out, and signs nobody out by itself", () => {
    startAs(signedIn("owner-1"));
    const asked: (() => void)[] = [];
    render(<ConsoleAccount locale="en" askFirst={(leave) => asked.push(leave)} />);

    open();
    press("Sign out");
    open();
    press("Sign out of all devices");
    expect(asked).toHaveLength(1); // the question about the devices comes first
    press("Sign out everywhere");

    expect(auth.signOut).not.toHaveBeenCalled();
    expect(screen.queryByRole("dialog")).toBeNull();
    asked[1]();
    expect(auth.signOut).toHaveBeenCalledExactlyOnceWith({ allDevices: true });
  });
});
