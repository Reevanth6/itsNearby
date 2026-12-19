import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { RenameDecision } from "@/lib/business-rename-api";
import { RenameDecisionForm } from "./RenameDecisionForm";

// ST-053 slice b0b (§21.3): outcome-named choices, a staff reason, an audit note that a rejection
// needs, and a confirm step before anything is sent.

function renderForm(isSending = false) {
  const onDecide = vi.fn<(decision: RenameDecision) => void>();
  const view = render(<RenameDecisionForm isSending={isSending} onDecide={onDecide} />);
  return { onDecide, ...view };
}

function save(name = "Save decision") {
  fireEvent.click(screen.getByRole("button", { name }));
}

function choose(decision: string, reasonCode: string) {
  fireEvent.click(screen.getByRole("radio", { name: decision }));
  fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
    target: { value: reasonCode },
  });
}

function noteField(): HTMLElement {
  return screen.getByRole("textbox", { name: /Note for the audit log/ });
}

describe("RenameDecisionForm", () => {
  it("asks for a decision first, on the first choice", () => {
    const { onDecide } = renderForm();
    save();
    expect(screen.getByRole("alert")).toHaveTextContent("Choose a decision.");
    expect(screen.getByRole("radio", { name: "Approve the new name" })).toHaveFocus();
    expect(onDecide).not.toHaveBeenCalled();
  });

  it("offers the reasons of the chosen decision, and asks for one", () => {
    renderForm();
    const reason = screen.getByRole("combobox", { name: "Reason" });
    fireEvent.click(screen.getByRole("radio", { name: "Approve the new name" }));
    expect(Array.from(reason.querySelectorAll("option"), (option) => option.value)).toEqual([
      "",
      "MATCHES_BUSINESS",
      "MINOR_CHANGE",
    ]);
    save();
    expect(screen.getByRole("alert")).toHaveTextContent("Choose a reason.");
    expect(reason).toHaveFocus();

    fireEvent.click(screen.getByRole("radio", { name: "Keep the current name" }));
    expect(Array.from(reason.querySelectorAll("option"), (option) => option.value)).toEqual([
      "",
      "MISLEADING",
      "IMPERSONATION",
      "CONTACT_OR_PROMOTION",
      "OTHER",
    ]);
  });

  it("needs a note of at least 10 characters for a rejection only", () => {
    const { onDecide } = renderForm();
    choose("Keep the current name", "MISLEADING");
    expect(noteField()).toHaveAccessibleName("Note for the audit log (staff only) (required)");
    fireEvent.change(noteField(), { target: { value: " too short " } });
    save();
    expect(screen.getByRole("alert")).toHaveTextContent("Say why, in at least 10 characters.");
    expect(noteField()).toHaveFocus();
    expect(onDecide).not.toHaveBeenCalled();

    choose("Approve the new name", "MATCHES_BUSINESS");
    expect(noteField()).toHaveAccessibleName("Note for the audit log (staff only) (optional)");
  });

  it.each([
    ["Approve the new name", "MINOR_CHANGE", "Customers will see the new name straight away"],
    ["Keep the current name", "IMPERSONATION", "customers keep seeing the current one"],
  ])("%s says what will happen first, and sends only on Confirm", (decision, reasonCode, says) => {
    const { onDecide } = renderForm();
    choose(decision, reasonCode);
    fireEvent.change(noteField(), { target: { value: "Checked the shop sign" } });
    save();
    expect(screen.getByRole("status")).toHaveTextContent(says);
    expect(onDecide).not.toHaveBeenCalled();
    save("Confirm");
    expect(onDecide).toHaveBeenCalledWith({
      decision: decision.startsWith("Approve") ? "APPROVE" : "REJECT",
      reasonCode,
      note: "Checked the shop sign",
    });
  });

  it("a change ends the confirmation", () => {
    const { onDecide } = renderForm();
    choose("Approve the new name", "MINOR_CHANGE");
    save();
    fireEvent.change(noteField(), { target: { value: "Also checked" } });
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(screen.queryByRole("button", { name: "Confirm" })).not.toBeInTheDocument();
    expect(onDecide).not.toHaveBeenCalled();
  });

  it("a sent decision ends the confirmation, so a refused one is asked again", () => {
    const { onDecide, rerender } = renderForm();
    choose("Approve the new name", "MINOR_CHANGE");
    save();
    save("Confirm");
    rerender(<RenameDecisionForm isSending onDecide={onDecide} />);
    expect(screen.getByRole("button", { name: "Saving…" })).toBeDisabled();
    rerender(<RenameDecisionForm isSending={false} onDecide={onDecide} />);
    expect(screen.getByRole("button", { name: "Save decision" })).toBeVisible();
  });
});
