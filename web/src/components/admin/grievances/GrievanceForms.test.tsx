import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { GrievanceDecisionForm, RevealForm } from "./GrievanceForms";

// OPS-01.3, security S-7 (ST-080 slice 3b): the reveal reason and the decision form.

describe("RevealForm", () => {
  it("asks for a reason of ten characters before revealing", () => {
    const onReveal = vi.fn();
    render(<RevealForm isSending={false} contact={null} onReveal={onReveal} />);
    const reason = screen.getByLabelText(/Why you need them/);
    fireEvent.change(reason, { target: { value: "short" } });
    fireEvent.click(screen.getByRole("button", { name: "Show contact details" }));
    expect(onReveal).not.toHaveBeenCalled();
    expect(reason).toHaveAttribute("aria-invalid", "true");
    expect(reason).toHaveAccessibleDescription("Write at least 10 characters.");
    expect(reason).toHaveFocus();

    fireEvent.change(reason, { target: { value: "  To call them back.  " } });
    fireEvent.click(screen.getByRole("button", { name: "Show contact details" }));
    expect(onReveal).toHaveBeenCalledWith("To call them back.");
    expect(reason).toHaveAttribute("aria-invalid", "false");
  });

  it("sends nothing while a call is on its way", () => {
    const onReveal = vi.fn();
    render(<RevealForm isSending contact={null} onReveal={onReveal} />);
    fireEvent.change(screen.getByLabelText(/Why you need them/), {
      target: { value: "To call them back." },
    });
    fireEvent.click(screen.getByRole("button", { name: "Show contact details" }));
    expect(onReveal).not.toHaveBeenCalled();
  });

  it("shows the revealed contacts, and says which were not given", () => {
    const { rerender } = render(
      <RevealForm
        isSending={false}
        contact={{ email: "a@example.com", phone: null }}
        onReveal={vi.fn()}
      />,
    );
    expect(screen.getByText("a@example.com")).toBeInTheDocument();
    expect(screen.getByText("Not given")).toBeInTheDocument();
    rerender(
      <RevealForm
        isSending={false}
        contact={{ email: null, phone: "+919800000001" }}
        onReveal={vi.fn()}
      />,
    );
    expect(screen.getByText("+919800000001")).toBeInTheDocument();
  });
});

describe("GrievanceDecisionForm", () => {
  it("offers the reasons of the chosen outcome and sends the decision", () => {
    const onDecide = vi.fn();
    render(<GrievanceDecisionForm isSending={false} onDecide={onDecide} />);
    const reason = screen.getByLabelText("Reason");
    expect(reason).toHaveValue("CONTENT_REMOVED");

    fireEvent.click(screen.getByLabelText("Rejected"));
    expect(reason).toHaveValue("NOT_A_VIOLATION");
    fireEvent.change(reason, { target: { value: "DUPLICATE" } });
    fireEvent.change(screen.getByLabelText("Note to the complainant"), {
      target: { value: "Same as your earlier ticket." },
    });
    fireEvent.change(screen.getByLabelText("Moderation case id (optional)"), {
      target: { value: "case-7" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Save the decision" }));
    expect(onDecide).toHaveBeenCalledWith({
      outcome: "REJECTED",
      reasonCode: "DUPLICATE",
      note: "Same as your earlier ticket.",
      linkedModerationCaseId: "case-7",
    });

    fireEvent.click(screen.getByLabelText("Resolved"));
    expect(reason).toHaveValue("CONTENT_REMOVED");
  });

  it("asks for a note of ten characters, and sends nothing while sending", () => {
    const onDecide = vi.fn();
    const { rerender } = render(<GrievanceDecisionForm isSending={false} onDecide={onDecide} />);
    const note = screen.getByLabelText("Note to the complainant");
    fireEvent.click(screen.getByRole("button", { name: "Save the decision" }));
    expect(note).toHaveAccessibleDescription("Write at least 10 characters.");
    expect(note).toHaveFocus();

    rerender(<GrievanceDecisionForm isSending onDecide={onDecide} />);
    fireEvent.change(note, { target: { value: "A long enough note." } });
    fireEvent.click(screen.getByRole("button", { name: "Save the decision" }));
    expect(onDecide).not.toHaveBeenCalled();
  });
});
