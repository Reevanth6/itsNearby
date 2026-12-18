import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { BranchDecision } from "@/lib/branch-review-api";
import { ContactDecisionForm } from "./ContactDecisionForm";

// ST-051 slice 5 (UX §29, §31, DEC-053 item 1): "Mark as checked" is the only decision, and it
// says first that the phones stay as they are.

function renderForm(isSending = false) {
  const onDecide = vi.fn<(decision: BranchDecision) => void>();
  render(<ContactDecisionForm isSending={isSending} onDecide={onDecide} />);
  return onDecide;
}

describe("ContactDecisionForm", () => {
  it("says what marking as checked does, and sends only on Confirm", () => {
    const onDecide = renderForm();
    const note = screen.getByRole("textbox", {
      name: "Note for the audit log (staff only) (optional)",
    });
    expect(note).toHaveAccessibleDescription("Don't paste phone numbers or addresses.");
    expect(note).toHaveAttribute("maxLength", "500");
    fireEvent.change(note, { target: { value: "Owner called" } });
    fireEvent.click(screen.getByRole("button", { name: "Mark as checked" }));
    expect(screen.getByRole("status")).toHaveTextContent(
      "The phones stay as they are, and this branch leaves the list. Press Confirm to save.",
    );
    expect(onDecide).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Confirm" }));
    expect(onDecide).toHaveBeenCalledWith({
      decision: "CLEAR",
      reasonCode: "PHONES_CONFIRMED",
      note: "Owner called",
    });
  });

  it("a change of the note ends the confirmation", () => {
    const onDecide = renderForm();
    fireEvent.click(screen.getByRole("button", { name: "Mark as checked" }));
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "Changed my mind" } });
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    fireEvent.click(screen.getByRole("button", { name: "Mark as checked" }));
    expect(onDecide).not.toHaveBeenCalled();
  });

  it("a sent decision ends the confirmation, so a refused one is asked again", () => {
    const onDecide = vi.fn<(decision: BranchDecision) => void>();
    const view = render(<ContactDecisionForm isSending={false} onDecide={onDecide} />);
    fireEvent.click(screen.getByRole("button", { name: "Mark as checked" }));
    fireEvent.click(screen.getByRole("button", { name: "Confirm" }));
    view.rerender(<ContactDecisionForm isSending onDecide={onDecide} />);
    view.rerender(<ContactDecisionForm isSending={false} onDecide={onDecide} />);
    expect(screen.getByRole("button", { name: "Mark as checked" })).toBeEnabled();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
  });

  it("is disabled and says so while the decision is sent", () => {
    renderForm(true);
    expect(screen.getByRole("button", { name: "Saving…" })).toBeDisabled();
  });
});
