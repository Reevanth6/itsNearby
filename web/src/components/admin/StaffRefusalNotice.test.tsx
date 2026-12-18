import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { StaffRefusalNotice } from "./StaffRefusalNotice";

// ST-051 slice 5 (UX §29): each page brings its own words for a refusal; sign-in and the
// authenticator stay the same everywhere.

type Refusal = "signed-out" | "factor-required" | "changed" | "gone";

const texts: Record<Refusal, string> = {
  "signed-out": "unused",
  "factor-required": "unused",
  changed: "It changed.",
  gone: "It's gone.",
};

describe("StaffRefusalNotice", () => {
  it("links a signed-out staff member to sign in and back", () => {
    render(
      <StaffRefusalNotice<Refusal>
        refusal="signed-out"
        returnTo="/admin/branches"
        texts={texts}
        retryLabels={{}}
      />,
    );
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/branches")),
    );
  });

  it("links to the authenticator when the staff factor is needed", () => {
    render(
      <StaffRefusalNotice<Refusal>
        refusal="factor-required"
        returnTo="/admin/branches"
        texts={texts}
        retryLabels={{}}
      />,
    );
    expect(screen.getByRole("link", { name: "Enter your authenticator code" })).toHaveAttribute(
      "href",
      `/admin/authenticator?returnTo=${encodeURIComponent("/admin/branches")}`,
    );
  });

  it("says the page's own words, with its retry button", () => {
    const onRetry = vi.fn();
    render(
      <StaffRefusalNotice<Refusal>
        refusal="changed"
        returnTo="/admin/branches"
        texts={texts}
        retryLabels={{ changed: "Reload it" }}
        onRetry={onRetry}
      />,
    );
    expect(screen.getByRole("alert")).toHaveTextContent("It changed. Reload it");
    fireEvent.click(screen.getByRole("button", { name: "Reload it" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("offers no button for a refusal a read can't cure, or without a way to retry", () => {
    const { rerender } = render(
      <StaffRefusalNotice<Refusal>
        refusal="gone"
        returnTo="/admin/branches"
        texts={texts}
        retryLabels={{ changed: "Reload it" }}
        onRetry={() => {}}
      />,
    );
    expect(screen.getByRole("alert")).toHaveTextContent("It's gone.");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();

    rerender(
      <StaffRefusalNotice<Refusal>
        refusal="changed"
        returnTo="/admin/branches"
        texts={texts}
        retryLabels={{ changed: "Reload it" }}
      />,
    );
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
