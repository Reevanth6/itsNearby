import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AdminLayout from "@/app/(console)/admin/layout";
import AdminHome from "@/app/(console)/admin/page";
import { noteSignOut, showSignOutNote } from "@/lib/sign-out-note";
import { closeDialogs, openDialogs, signedIn } from "@/test/consents";
import { become, GUEST, startAs, UNKNOWN } from "@/test/session-store";

// BUG-063: a staff member's sign-out, and what stays on the page for the next one.
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);
const nav = vi.hoisted(() => ({ path: "/admin" }));
vi.mock("next/navigation", () => ({ usePathname: () => nav.path }));

const page = () => (
  <AdminLayout>
    <main>
      <input aria-label="Reason" />
    </main>
  </AdminLayout>
);
const show = () => render(page());
const reason = () => screen.getByLabelText<HTMLInputElement>("Reason");
const type = (value: string) => fireEvent.change(reason(), { target: { value } });
const press = (name: string) => fireEvent.click(screen.getByRole("button", { name }));

beforeEach(openDialogs);
afterEach(() => {
  cleanup();
  closeDialogs();
  localStorage.clear();
  showSignOutNote(null);
  nav.path = "/admin";
});

describe("a staff page", () => {
  it("keeps nothing of a person who signed out, for a guest or for the next", () => {
    startAs(signedIn("staff-1"));
    show();
    type("My half-written decision");

    become(GUEST);
    expect(reason()).toHaveValue("");

    type("as a guest");
    become(signedIn("staff-2"));
    // Typed before the session was there: it stays, as on a page load.
    expect(reason()).toHaveValue("as a guest");
  });

  it("begins anew when another person signed in, in another tab", () => {
    startAs(signedIn("staff-1"));
    show();
    type("My half-written decision");

    become(signedIn("staff-2"));

    expect(reason()).toHaveValue("");
  });

  it("keeps what was typed before the page load found its session, and at a renewal", () => {
    startAs(UNKNOWN);
    show();
    type("Typed at once");

    become(signedIn("staff-1"));
    become(signedIn("staff-1"));

    expect(reason()).toHaveValue("Typed at once");
  });
});

describe("the staff's account menu", () => {
  const account = () => screen.getByRole("button", { name: "Account" });

  it("stays open while the page under it is pressed, or that press would miss", () => {
    startAs(signedIn("staff-1"));
    show();
    press("Account");

    fireEvent.blur(account(), { relatedTarget: reason() });
    expect(account()).toHaveAttribute("aria-expanded", "true");

    press("Account");
    expect(account()).toHaveAttribute("aria-expanded", "false");
  });

  it("is closed on the next page", () => {
    startAs(signedIn("staff-1"));
    const { rerender } = show();
    press("Account");

    nav.path = "/admin/reports";
    rerender(page());

    expect(account()).toHaveAttribute("aria-expanded", "false");
  });
});

describe("the staff home", () => {
  const showHome = () =>
    render(
      <AdminLayout>
        <AdminHome />
      </AdminLayout>,
    );

  it("asks to sign in after a sign-out, with the keyboard there", () => {
    startAs(signedIn("staff-1"));
    showHome();
    press("Account");
    press("Sign out");

    const signIn = screen.getByRole("link", { name: "Sign in" });
    expect(signIn).toHaveAttribute("href", "/en/signin?returnTo=%2Fadmin");
    expect(signIn).toHaveFocus();
    expect(screen.queryByRole("link", { name: "Grievances" })).not.toBe(null); // the menu's own
    expect(screen.queryByRole("link", { name: "Searches that found nothing" })).toBeNull();
  });

  it("tells of a sign-out our server hasn't confirmed (DEC-097)", () => {
    startAs(GUEST);
    noteSignOut("this");
    showSignOutNote();

    showHome();

    expect(screen.getByRole("alert")).toHaveTextContent("our server hasn't confirmed it yet");
    expect(screen.getByRole("banner")).toContainElement(screen.getByRole("alert"));
  });
});
