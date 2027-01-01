import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fieldErrors } from "@/test/field-errors";
import { DecisionForm } from "./DecisionForm";
import { aCase } from "./fixtures";

// AD-03 / API-90.4 (ST-052 slice 3): the decision, its reason, the note the claimant reads, and the
// optional status of each piece of evidence.

const keptEvidence = aCase().evidence.map((item) => ({ ...item, isPurged: false }));

function renderForm(isAppeal = false, isSending = false) {
  const onDecide = vi.fn();
  render(
    <DecisionForm
      isAppeal={isAppeal}
      evidence={keptEvidence}
      isSending={isSending}
      onDecide={onDecide}
    />,
  );
  return onDecide;
}

const record = () => fireEvent.click(screen.getByRole("button", { name: "Record decision" }));

describe("DecisionForm", () => {
  it("asks for a reason first", () => {
    const onDecide = renderForm();
    record();
    expect(fieldErrors()).toEqual(["Choose a reason."]);
    expect(screen.getByLabelText("Reason")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Reason")).toHaveAccessibleDescription("Choose a reason.");
    expect(onDecide).not.toHaveBeenCalled();
  });

  it("approves with a reason, no note needed, and the evidence statuses set", () => {
    const onDecide = renderForm();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    fireEvent.change(screen.getByLabelText(/Internal note/), {
      target: { value: "Checked GSTIN" },
    });
    const [first, second] = screen.getAllByRole("combobox").slice(1);
    fireEvent.change(first, { target: { value: "ACCEPTED" } });
    fireEvent.change(second, { target: { value: "REJECTED" } });
    fireEvent.change(second, { target: { value: "" } });
    record();
    expect(onDecide).toHaveBeenCalledWith({
      decision: "APPROVE",
      reasonCode: "DOCUMENTS_VERIFIED",
      note: "",
      internalNote: "Checked GSTIN",
      evidenceDecisions: [{ evidenceId: "evidence-1", status: "ACCEPTED" }],
    });
    expect(fieldErrors()).toEqual([]);
  });

  it("needs a note the claimant can act on when rejecting", () => {
    const onDecide = renderForm();
    fireEvent.click(screen.getByLabelText("Reject"));
    expect(screen.getByLabelText(/Note to the claimant \(required\)/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "MISMATCH" } });
    fireEvent.change(screen.getByLabelText(/Note to the claimant/), {
      target: { value: "Too short" },
    });
    record();
    expect(fieldErrors()).toEqual([expect.stringContaining("at least 10 characters")]);
    expect(screen.getByLabelText(/Note to the claimant/)).toHaveAccessibleDescription(
      /The claimant sees this note\. .*at least 10 characters/,
    );
    expect(screen.getByLabelText("Reason")).toHaveAttribute("aria-invalid", "false");

    fireEvent.change(screen.getByLabelText(/Note to the claimant/), {
      target: { value: "The name on the bill differs." },
    });
    expect(fieldErrors()).toEqual([]);
    record();
    expect(onDecide).toHaveBeenCalledWith(
      expect.objectContaining({ decision: "REJECT", reasonCode: "MISMATCH" }),
    );
  });

  it("clears the reason when the decision changes", () => {
    renderForm();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    fireEvent.click(screen.getByLabelText("Ask for more information"));
    expect(screen.getByLabelText("Reason")).toHaveValue("");
  });

  it("offers the appeal decisions on an appeal", () => {
    const onDecide = renderForm(true);
    expect(screen.queryByLabelText("Approve")).toBeNull();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DECISION_ERROR" } });
    record();
    expect(onDecide).toHaveBeenCalledWith(expect.objectContaining({ decision: "UPHOLD" }));
  });

  it("shows the sending state", () => {
    renderForm(false, true);
    expect(screen.getByRole("button", { name: "Sending…" })).toBeDisabled();
  });

  it("sends no status for a file that was deleted after one was chosen (DEC-128)", () => {
    const onDecide = vi.fn();
    const form = (evidence: typeof keptEvidence) => (
      <DecisionForm isAppeal={false} evidence={evidence} isSending={false} onDecide={onDecide} />
    );
    const { rerender } = render(form(keptEvidence));
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    fireEvent.change(screen.getByLabelText("GST certificate"), { target: { value: "ACCEPTED" } });
    rerender(form(keptEvidence.map((item, at) => (at === 0 ? { ...item, isPurged: true } : item))));
    expect(screen.queryByLabelText("GST certificate")).toBeNull();
    record();
    expect(onDecide).toHaveBeenCalledWith(expect.objectContaining({ evidenceDecisions: [] }));
  });

  it("leaves out the evidence choices when there is none", () => {
    render(<DecisionForm isAppeal={false} evidence={[]} isSending={false} onDecide={vi.fn()} />);
    expect(screen.queryByText("Evidence (optional)")).toBeNull();
  });
});
