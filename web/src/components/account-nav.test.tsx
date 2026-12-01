import { fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import { AccountNav } from "./account-nav";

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

    fireEvent.click(screen.getByRole("button", { name: "Sign out" }));

    expect(auth.signOut).toHaveBeenCalledOnce();
    expect(screen.queryByRole("link", { name: "Sign in" })).not.toBeInTheDocument();
  });
});
