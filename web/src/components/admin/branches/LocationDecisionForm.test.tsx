import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { BranchDecision } from "@/lib/branch-review-api";
import { fieldErrors } from "@/test/field-errors";
import type { LocationVariant } from "./labels";
import { LocationDecisionForm } from "./LocationDecisionForm";

// ST-051 slice 5 (UX §29, §31, S-16): outcome-named choices, a staff reason, an audit note that a
// rejection needs, and a confirm step before anything is sent.

function renderForm(variant: LocationVariant = "published", isSending = false) {
  const onDecide = vi.fn<(decision: BranchDecision) => void>();
  const view = render(
    <LocationDecisionForm variant={variant} isSending={isSending} onDecide={onDecide} />,
  );
  return { onDecide, ...view };
}

function save(name = "Save decision") {
  fireEvent.click(screen.getByRole("button", { name }));
}

function noteField(): HTMLElement {
  return screen.getByRole("textbox", { name: /Note for the audit log/ });
}

describe("LocationDecisionForm", () => {
  it.each([
    ["published", "Use the proposed location", "Keep the current location"],
    ["unlisted", "Use the proposed location", "Keep the current location"],
    ["draft", "Accept the location", "Remove the flagged location"],
  ] as const)("names the %s branch's choices by what they do", (variant, clear, reject) => {
    renderForm(variant);
    expect(screen.getByRole("group", { name: "Decision" })).toBeVisible();
    expect(screen.getByRole("radio", { name: clear })).not.toBeChecked();
    expect(screen.getByRole("radio", { name: reject })).not.toBeChecked();
  });

  it("asks for a decision first, on the choices, and moves focus there", () => {
    const { onDecide } = renderForm();
    save();
    const first = screen.getByRole("radio", { name: "Use the proposed location" });
    expect(fieldErrors()).toEqual(["Choose a decision."]);
    expect(first).toHaveFocus();
    expect(first).toHaveAttribute("aria-invalid", "true");
    expect(first).toHaveAccessibleDescription("Choose a decision.");
    expect(screen.getByRole("radio", { name: "Keep the current location" })).toHaveAttribute(
      "aria-invalid",
      "true",
    );
    expect(onDecide).not.toHaveBeenCalled();
  });

  it("offers the reasons of the chosen decision, and asks for one", () => {
    renderForm();
    const reason = screen.getByRole("combobox", { name: "Reason" });
    expect(reason.querySelectorAll("option")).toHaveLength(1);

    fireEvent.click(screen.getByRole("radio", { name: "Use the proposed location" }));
    expect(Array.from(reason.querySelectorAll("option"), (option) => option.textContent)).toEqual([
      "Choose a reason",
      "The location is right",
      "The owner confirmed it",
    ]);
    save();
    expect(fieldErrors()).toEqual(["Choose a reason."]);
    expect(reason).toHaveFocus();
    expect(reason).toHaveAccessibleDescription("Choose a reason.");

    fireEvent.change(reason, { target: { value: "OWNER_CONFIRMED" } });
    expect(fieldErrors()).toEqual([]);
    // The other decision has reasons of its own, so one is asked for again.
    fireEvent.click(screen.getByRole("radio", { name: "Keep the current location" }));
    expect(fieldErrors()).toEqual(["Choose a reason."]);
    expect(Array.from(reason.querySelectorAll("option"), (option) => option.value)).toEqual([
      "",
      "LOCATION_NOT_CONFIRMED",
      "SUSPECTED_TAKEOVER",
      "OTHER",
    ]);
  });

  it("needs a note of at least 10 characters for a rejection", () => {
    const { onDecide } = renderForm();
    expect(noteField()).toHaveAccessibleName("Note for the audit log (staff only) (optional)");
    fireEvent.click(screen.getByRole("radio", { name: "Keep the current location" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "LOCATION_NOT_CONFIRMED" },
    });
    expect(noteField()).toHaveAccessibleName("Note for the audit log (staff only) (required)");
    fireEvent.change(noteField(), { target: { value: "  too short  " } });
    save();
    expect(fieldErrors()).toEqual(["Say why, in at least 10 characters."]);
    expect(noteField()).toHaveFocus();
    expect(noteField()).toHaveAttribute("aria-invalid", "true");
    expect(noteField()).toHaveAccessibleDescription(
      "Don't paste phone numbers or addresses. Say why, in at least 10 characters.",
    );
    expect(onDecide).not.toHaveBeenCalled();

    fireEvent.change(noteField(), { target: { value: "The pin is on a lake" } });
    expect(fieldErrors()).toEqual([]);
    expect(noteField()).toHaveAccessibleDescription("Don't paste phone numbers or addresses.");
  });

  it("limits the note to 500 characters", () => {
    renderForm();
    expect(noteField()).toHaveAttribute("maxLength", "500");
  });

  it("says what will happen first, and sends only on Confirm", () => {
    const { onDecide } = renderForm();
    fireEvent.click(screen.getByRole("radio", { name: "Use the proposed location" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "OWNER_CONFIRMED" },
    });
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    save();
    expect(screen.getByRole("status")).toHaveTextContent(
      "Customers will see the proposed location straight away, and search will update. Press " +
        "Confirm to save.",
    );
    expect(onDecide).not.toHaveBeenCalled();
    save("Confirm");
    expect(onDecide).toHaveBeenCalledWith({
      decision: "CLEAR",
      reasonCode: "OWNER_CONFIRMED",
      note: "",
    });
  });

  it.each([
    ["published", "Keep the current location", "customers keep seeing the current one"],
    ["unlisted", "Use the proposed location", "Customers see it if the branch is shown again"],
    ["unlisted", "Keep the current location", "dropped and the current one stays"],
    ["draft", "Accept the location", "The owner can publish the branch with this location"],
    ["draft", "Remove the flagged location", "must set a location again before publishing"],
  ] as const)("on a %s branch, %s says what it does", (variant, choice, consequence) => {
    renderForm(variant);
    fireEvent.click(screen.getByRole("radio", { name: choice }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: {
        value:
          choice.startsWith("Keep") || choice.startsWith("Remove") ? "OTHER" : "LOCATION_CONFIRMED",
      },
    });
    fireEvent.change(noteField(), { target: { value: "Checked with the owner" } });
    save();
    expect(screen.getByRole("status")).toHaveTextContent(consequence);
  });

  it.each([
    [
      "the decision",
      () => fireEvent.click(screen.getByRole("radio", { name: "Keep the current location" })),
    ],
    [
      "the reason",
      () =>
        fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
          target: { value: "LOCATION_CONFIRMED" },
        }),
    ],
    ["the note", () => fireEvent.change(noteField(), { target: { value: "Also checked" } })],
  ])("a change of %s ends the confirmation", (_, change) => {
    const { onDecide } = renderForm();
    fireEvent.click(screen.getByRole("radio", { name: "Use the proposed location" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "OWNER_CONFIRMED" },
    });
    save();
    expect(screen.getByRole("button", { name: "Confirm" })).toBeVisible();
    change();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(screen.queryByRole("button", { name: "Confirm" })).not.toBeInTheDocument();
    expect(onDecide).not.toHaveBeenCalled();
  });

  it("a refused check after a confirmation ends it too", () => {
    renderForm();
    fireEvent.click(screen.getByRole("radio", { name: "Use the proposed location" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "LOCATION_CONFIRMED" },
    });
    save();
    fireEvent.click(screen.getByRole("radio", { name: "Keep the current location" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "OTHER" },
    });
    save();
    expect(fieldErrors()).toEqual(["Say why, in at least 10 characters."]);
    expect(screen.getByRole("button", { name: "Save decision" })).toBeVisible();
  });

  it("a sent decision ends the confirmation, so a refused one is asked again", () => {
    const { onDecide, rerender } = renderForm();
    fireEvent.click(screen.getByRole("radio", { name: "Use the proposed location" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "OWNER_CONFIRMED" },
    });
    save();
    save("Confirm");
    rerender(<LocationDecisionForm variant="published" isSending onDecide={onDecide} />);
    rerender(<LocationDecisionForm variant="published" isSending={false} onDecide={onDecide} />);
    expect(screen.getByRole("button", { name: "Save decision" })).toBeEnabled();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(screen.getByRole("radio", { name: "Use the proposed location" })).toBeChecked();
  });

  it("is disabled and says so while the decision is sent", () => {
    renderForm("published", true);
    expect(screen.getByRole("button", { name: "Saving…" })).toBeDisabled();
  });
});
