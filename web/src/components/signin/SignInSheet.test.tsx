import { cleanup, createEvent, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { SignInLink } from "./SignInLink";
import { SignInSheetHost } from "./SignInSheet";

// ST-097d (SCR-MC-18, DEC-082): sign-in as a sheet over the page. The steps have their own tests.
const nav = vi.hoisted(() => ({ path: "/en/b/ravi" }));
vi.mock("next/navigation", () => ({ usePathname: () => nav.path }));
const loadPage = vi.hoisted(() => vi.fn());
vi.mock("@/lib/navigate", () => ({ loadPage }));
vi.mock("@/app/[locale]/signin/SignInForm", () => ({
  SignInForm: (props: { onSignedIn: () => void; onBrowse: () => void }) => (
    <>
      <button onClick={props.onSignedIn}>signed in</button>
      <button onClick={props.onBrowse}>browse</button>
    </>
  ),
}));

const link = (returnTo = "/en/b/ravi?action=call", title?: string) => (
  <SignInLink locale="en" returnTo={returnTo} title={title}>
    Call
  </SignInLink>
);
const page = (inside = link(undefined, "Sign in to call Ravi Plumbing")) => (
  <SignInSheetHost locale="en">{inside}</SignInSheetHost>
);
const theLink = () => screen.getByRole("link", { name: "Call" });
const sheet = (name = "Sign in to call Ravi Plumbing") => screen.queryByRole("dialog", { name });

/** Clicks as a browser does, and says whether the link was left to it. */
function click(init?: MouseEventInit): boolean {
  const event = createEvent.click(theLink(), init);
  // jsdom can't follow a link; that the sheet let it go is what matters.
  let isFollowed = false;
  const watch = (seen: Event) => {
    isFollowed = !seen.defaultPrevented;
    seen.preventDefault();
  };
  window.addEventListener("click", watch, { once: true });
  fireEvent(theLink(), event);
  return isFollowed;
}

beforeEach(() => {
  nav.path = "/en/b/ravi";
  loadPage.mockClear();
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

describe("the sign-in sheet", () => {
  it("opens over the page for what was tapped, and loads it once signed in", () => {
    render(page());
    expect(sheet()).toBeNull();

    click();
    expect(sheet()).toBeVisible();
    fireEvent.click(screen.getByRole("button", { name: "signed in" }));

    expect(loadPage).toHaveBeenCalledExactlyOnceWith("/en/b/ravi?action=call");
  });

  it("stays while the link that opened it goes: the session starts before the consents", () => {
    const { rerender } = render(page());
    click();

    rerender(page(<p>Account</p>));

    expect(sheet()).toBeVisible();
  });

  it("never leaves the site, whatever it is asked to open", () => {
    render(page(link("//evil.example/phish")));
    click();

    fireEvent.click(screen.getByRole("button", { name: "signed in" }));

    expect(sheet("Sign in")).toBeVisible();
    expect(loadPage).toHaveBeenCalledWith("/en");
  });

  it.each(["/en/grievance", "/en/b/ravi/report", "/kn/b/ravi/o/tap-1/report"])(
    "BUG-052: on %s it only closes, so what was written stays, and the focus goes to Account",
    (path) => {
      nav.path = path;
      const { rerender } = render(page(link(path)));
      theLink().focus();
      click();
      // As the header does once the code is right: "Account" in the link's place.
      rerender(
        page(
          <div className="account-menu">
            <button>Account</button>
          </div>,
        ),
      );

      fireEvent.click(screen.getByRole("button", { name: "signed in" }));

      expect(sheet("Sign in")).toBeNull();
      expect(loadPage).not.toHaveBeenCalled();
      expect(screen.getByRole("button", { name: "Account" })).toHaveFocus();
    },
  );

  it.each([
    ["to another page from there", "/en/grievance", "/en/account"],
    ["on a page that keeps nothing typed", "/en/b/ravi", "/en/b/ravi"],
  ])("loads the page %s", (_where, path, returnTo) => {
    nav.path = path;
    render(page(link(returnTo)));
    click();

    fireEvent.click(screen.getByRole("button", { name: "signed in" }));

    expect(loadPage).toHaveBeenCalledExactlyOnceWith(returnTo);
  });

  it.each([
    ["its button", () => fireEvent.click(screen.getByRole("button", { name: "Close sign-in" }))],
    ["Continue browsing", () => fireEvent.click(screen.getByRole("button", { name: "browse" }))],
    ["Esc", () => fireEvent(sheet()!, new Event("cancel", { cancelable: true }))],
  ])("closes with %s, and the focus goes back to the link", (_how, close) => {
    render(page());
    theLink().focus();
    click();

    close();

    expect(sheet()).toBeNull();
    expect(theLink()).toHaveFocus();
    expect(loadPage).not.toHaveBeenCalled();
  });

  it("goes when another page comes under it", () => {
    const { rerender } = render(page());
    click();

    nav.path = "/en";
    rerender(page());

    expect(sheet()).toBeNull();
  });
});

describe("the link is still a link", () => {
  const href = `/en/signin?returnTo=${encodeURIComponent("/en/b/ravi?action=call")}`;

  it.each([{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { altKey: true }])(
    "for a new tab or window (%o)",
    (keys) => {
      render(page());

      expect(click(keys)).toBe(true);
      expect(theLink()).toHaveAttribute("href", href);
      expect(sheet()).toBeNull();
    },
  );

  it("where there is no sheet", () => {
    render(link());

    expect(theLink()).toHaveAttribute("href", href);
    expect(click()).toBe(true);
  });
});
