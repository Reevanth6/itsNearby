import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { SignInSheetHost } from "@/components/signin/SignInSheet";
import { closeDialogs, openDialogs, signedIn } from "@/test/consents";
import { become, GUEST, startAs, UNKNOWN } from "@/test/session-store";
import { ForBusinessesLink, StartListing } from "./BusinessLinks";

// BUG-051 (SCR-WC-13, design §3): where the customer site's ways to a business lead.
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);
vi.mock("next/navigation", () => ({ usePathname: () => "/en/for-business" }));
// The steps of signing in have their own tests.
vi.mock("@/app/[locale]/signin/SignInForm", () => ({ SignInForm: () => null }));

beforeEach(openDialogs);
afterEach(() => {
  cleanup();
  closeDialogs();
});

const link = (name: string) => screen.getByRole("link", { name });

describe("For businesses", () => {
  it.each([
    ["a guest", GUEST],
    ["whoever it is until the session is known", UNKNOWN],
  ])("leads %s to the page that says what a listing is", (_who, session) => {
    startAs(session);
    render(<ForBusinessesLink locale="kn">For businesses</ForBusinessesLink>);

    expect(link("For businesses")).toHaveAttribute("href", "/kn/for-business");
  });

  it("leads a signed-in person to their business, and to the page again once signed out", () => {
    startAs(signedIn("u1"));
    render(<ForBusinessesLink locale="en">For businesses</ForBusinessesLink>);
    expect(link("For businesses")).toHaveAttribute("href", "/provider");

    become(GUEST);

    expect(link("For businesses")).toHaveAttribute("href", "/en/for-business");
  });
});

describe("List your business", () => {
  it("asks a guest to sign in for it, over the page, and then begins", () => {
    startAs(GUEST);
    render(
      <SignInSheetHost locale="en">
        <StartListing locale="en" />
      </SignInSheetHost>,
    );
    expect(link("List your business")).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fprovider%2Fonboarding",
    );

    fireEvent.click(link("List your business"));

    expect(screen.getByRole("dialog", { name: "Sign in to list your business" })).toBeVisible();
  });

  it("begins at once for a signed-in person", () => {
    startAs(signedIn("u1"));
    render(<StartListing locale="en" />);

    expect(link("List your business")).toHaveAttribute("href", "/provider/onboarding");
  });
});
