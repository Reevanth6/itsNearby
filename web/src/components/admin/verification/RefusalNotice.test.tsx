import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { RefusalNotice } from "./RefusalNotice";

// ST-052 slice 3: a refused read says what to do next, where there is something to do.

describe("RefusalNotice", () => {
  it("links a signed-out reviewer to sign in and back", () => {
    render(<RefusalNotice refusal="signed-out" returnTo="/admin/verification" />);
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("verification"),
    );
  });

  it("links to the authenticator when the staff factor is needed", () => {
    render(<RefusalNotice refusal="factor-required" returnTo="/admin/verification" />);
    expect(screen.getByRole("link", { name: "Enter your authenticator code" })).toBeInTheDocument();
  });

  it("explains anything else", () => {
    render(<RefusalNotice refusal="conflict-of-interest" returnTo="/admin/verification" />);
    expect(screen.getByRole("alert")).not.toBeEmptyDOMElement();
  });
});
