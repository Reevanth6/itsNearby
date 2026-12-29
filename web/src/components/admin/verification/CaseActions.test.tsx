import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { LinkCandidate } from "@/lib/verification-api";
import { fieldErrors } from "@/test/field-errors";
import { EscalateForm, LinkForm } from "./CaseActions";

// AD-03 (DEC-045, ST-052 design §27–§30): Escalate and Link to existing listing, each with an
// internal note the claimant never reads (S-5).

const candidates: LinkCandidate[] = [
  {
    businessId: "business-9",
    name: "Lakshmi Stores",
    localityName: null,
    matchScore: "MEDIUM",
    claimable: true,
  },
  {
    businessId: "business-8",
    name: "Lakshmi Stores Verified",
    localityName: "Jayanagar",
    matchScore: "HIGH",
    claimable: false,
  },
];

function press(name: string) {
  fireEvent.click(screen.getByRole("button", { name }));
}

describe("EscalateForm", () => {
  it("asks for a reason, then a note, tied to their fields", () => {
    const onEscalate = vi.fn();
    render(<EscalateForm isSending={false} onEscalate={onEscalate} />);
    press("Escalate");
    expect(fieldErrors()).toEqual([
      "Choose a reason.",
      expect.stringContaining("at least 10 characters"),
    ]);
    expect(screen.getByLabelText("Escalation reason")).toHaveAccessibleDescription(
      "Choose a reason.",
    );
    fireEvent.change(screen.getByLabelText("Escalation reason"), { target: { value: "OTHER" } });
    expect(fieldErrors()).toEqual([expect.stringContaining("at least 10 characters")]);
    press("Escalate");
    expect(screen.getByLabelText("Why escalate (required)")).toHaveAttribute(
      "aria-invalid",
      "true",
    );
    expect(fieldErrors()).toEqual([expect.stringContaining("at least 10 characters")]);
    expect(onEscalate).not.toHaveBeenCalled();
  });

  it("says the note stays with staff, and sends the escalation", () => {
    const onEscalate = vi.fn();
    render(<EscalateForm isSending={false} onEscalate={onEscalate} />);
    expect(screen.getByText("Internal note: the claimant won't see this.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Escalation reason"), {
      target: { value: "EVIDENCE_UNCLEAR" },
    });
    fireEvent.change(screen.getByLabelText("Why escalate (required)"), {
      target: { value: "The photo is blurred." },
    });
    press("Escalate");
    expect(onEscalate).toHaveBeenCalledWith({
      reasonCode: "EVIDENCE_UNCLEAR",
      note: "The photo is blurred.",
    });
    expect(fieldErrors()).toEqual([]);
  });

  it("can't be sent twice while sending", () => {
    render(<EscalateForm isSending onEscalate={vi.fn()} />);
    expect(screen.getByRole("button", { name: "Sending…" })).toBeDisabled();
  });
});

describe("LinkForm", () => {
  function renderLink(isSending = false) {
    const onLink = vi.fn();
    render(
      <LinkForm
        draftName="Laxmi Store"
        candidates={candidates}
        isSending={isSending}
        onLink={onLink}
      />,
    );
    return onLink;
  }

  it("lists the matches, a verified one not choosable", () => {
    renderLink();
    expect(screen.getByLabelText(/Lakshmi Stores \(possible match\)/)).toBeEnabled();
    expect(
      screen.getByLabelText(
        /Lakshmi Stores Verified, Jayanagar \(strong match; has a verified owner/,
      ),
    ).toBeDisabled();
  });

  it("asks for a listing, then a note", () => {
    const onLink = renderLink();
    press("Link the claim");
    expect(fieldErrors()).toEqual([
      "Choose a listing.",
      expect.stringContaining("at least 10 characters"),
    ]);
    // On each choice: a phone's screen reader doesn't read a group's description (BUG-050).
    for (const listing of screen.getAllByRole("radio"))
      expect(listing).toHaveAccessibleDescription("Choose a listing.");
    fireEvent.click(screen.getByLabelText(/Lakshmi Stores \(possible match\)/));
    press("Link the claim");
    expect(fieldErrors()).toEqual([expect.stringContaining("at least 10 characters")]);
    expect(onLink).not.toHaveBeenCalled();
  });

  it("names both businesses before it links", () => {
    const onLink = renderLink();
    fireEvent.click(screen.getByLabelText(/Lakshmi Stores \(possible match\)/));
    fireEvent.change(screen.getByLabelText("Why link (required)"), {
      target: { value: "Same shop, same phone." },
    });
    press("Link the claim");
    expect(screen.getByRole("status")).toHaveTextContent(
      'The claim will move from "Laxmi Store" to "Lakshmi Stores"',
    );
    expect(onLink).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText("Why link (required)"), {
      target: { value: "Same shop, same phone!" },
    });
    expect(screen.queryByRole("status")).toBeNull();
    press("Link the claim");
    press("Confirm the link");
    expect(onLink).toHaveBeenCalledWith({
      businessId: "business-9",
      note: "Same shop, same phone!",
    });
  });

  it("can't be sent twice while sending", () => {
    renderLink(true);
    expect(screen.getByRole("button", { name: "Sending…" })).toBeDisabled();
  });
});
