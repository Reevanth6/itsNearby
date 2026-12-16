import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { GrievanceRefusalNotice } from "./GrievanceRefusalNotice";

// ST-080 slice 3b: a refused read or action, with the way forward.

describe("GrievanceRefusalNotice", () => {
  it("sends a signed-out caller to sign in and back", () => {
    render(<GrievanceRefusalNotice refusal="signed-out" returnTo="/admin/grievances" />);
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("grievances"),
    );
  });

  it("sends a caller without the staff factor to the authenticator", () => {
    render(<GrievanceRefusalNotice refusal="factor-required" returnTo="/admin/grievances" />);
    expect(screen.getByRole("link", { name: "Enter your authenticator code" })).toBeInTheDocument();
  });

  it("offers a reload when a fresh read can cure the refusal", () => {
    const onRetry = vi.fn();
    render(<GrievanceRefusalNotice refusal="changed" returnTo="/x" onRetry={onRetry} />);
    fireEvent.click(screen.getByRole("button", { name: "Reload the ticket" }));
    expect(onRetry).toHaveBeenCalled();
  });

  it("only explains a refusal a reload can't cure, or when there is nothing to retry", () => {
    const { rerender } = render(
      <GrievanceRefusalNotice refusal="conflict-of-interest" returnTo="/x" onRetry={vi.fn()} />,
    );
    expect(screen.getByRole("alert")).toHaveTextContent("another staff member must handle it");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    rerender(<GrievanceRefusalNotice refusal="unavailable" returnTo="/x" />);
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
