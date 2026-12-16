import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aCase, summaryItem } from "@/components/admin/verification/fixtures";
import type { Session } from "@/lib/auth";
import type { CaseSummary, Decision, Outcome, VerificationCase } from "@/lib/verification-api";
import VerificationCasePage from "./page";

// SCR-AD-03 (ST-052 slice 3): one case, taking it, and deciding it.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ useParams: () => ({ caseId: "case-1" }) }));

const api = vi.hoisted(() => ({
  readCase: vi.fn<(caseId: string) => Promise<Outcome<VerificationCase>>>(),
  takeCase: vi.fn<(caseId: string, reassign: boolean) => Promise<Outcome<CaseSummary>>>(),
  decide:
    vi.fn<
      (caseId: string, version: number, decision: Decision) => Promise<Outcome<VerificationCase>>
    >(),
  openEvidence: vi.fn(),
}));
vi.mock("@/lib/verification-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

beforeEach(() => {
  auth.session = moderator;
  api.readCase.mockReset().mockResolvedValue({ status: "done", value: aCase() });
  api.takeCase.mockReset().mockResolvedValue({ status: "done", value: summaryItem });
  api.decide.mockReset().mockResolvedValue({ status: "done", value: aCase() });
});

async function renderPage() {
  await act(async () => {
    render(<VerificationCasePage />);
  });
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

describe("VerificationCasePage", () => {
  it("waits for the session, then for the case", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByText("Loading…")).toBeInTheDocument();

    auth.session = moderator;
    api.readCase.mockReturnValue(new Promise(() => {}));
    await renderPage();
    expect(screen.getByText("Loading the case…")).toBeInTheDocument();
  });

  it("asks a guest to sign in and come back", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("case-1"),
    );
  });

  it("offers to try again when the case could not be read", async () => {
    api.readCase.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await click("Try again");
    expect(api.readCase).toHaveBeenCalledTimes(2);
    expect(
      screen.getByRole("heading", { level: 1, name: "Sri Lakshmi Stores" }),
    ).toBeInTheDocument();
  });

  it("counts claims and files in words", async () => {
    api.readCase.mockResolvedValue({
      status: "done",
      value: aCase((found) => {
        found.history.responses = [{ note: "Two", evidenceCount: 2, at: "2026-12-15T07:00:00Z" }];
      }),
    });
    await renderPage();
    expect(screen.getByText(/0 other claims/)).toBeInTheDocument();
    expect(screen.getByText(/with 2 files: Two/)).toBeInTheDocument();
  });

  it("explains a refused read", async () => {
    api.readCase.mockResolvedValue({ status: "refused", refusal: "not-found" });
    await renderPage();
    expect(screen.getByRole("alert")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Back to the queue" })).toBeInTheDocument();
  });

  it("shows the case, its signals, rivals and history", async () => {
    api.readCase.mockResolvedValue({
      status: "done",
      value: aCase((found) => {
        found.riskSignals = ["NEW_ACCOUNT"];
        found.business.isClaimantsDraft = true;
        found.claim.note = null;
        found.claimant.otherClaims = [
          {
            claimId: "claim-2",
            businessName: "Other",
            status: "REJECTED",
            createdAt: "2026-12-01T00:00:00Z",
          },
        ];
        found.conflicts = [
          {
            claimId: "claim-3",
            maskedPhone: "+91******0003",
            status: "SUBMITTED",
            submittedAt: null,
          },
        ];
        found.history.moves.push({
          from: "SUBMITTED",
          to: "UNDER_REVIEW",
          reasonCode: "ASSIGNED",
          isByStaff: true,
          at: "2026-12-15T06:30:00Z",
        });
        found.history.responses = [
          { note: "Here is the bill", evidenceCount: 1, at: "2026-12-15T07:00:00Z" },
        ];
        found.history.appeals = [
          { reason: "Please look again", status: "OPEN", at: "2026-12-15T08:00:00Z" },
        ];
      }),
    });
    await renderPage();
    expect(
      screen.getByRole("heading", { level: 1, name: "Sri Lakshmi Stores" }),
    ).toBeInTheDocument();
    expect(screen.getByText("New account")).toBeInTheDocument();
    expect(screen.getByText(/the claimant's own draft/)).toBeInTheDocument();
    expect(screen.getByText(/1 other claim/)).toBeInTheDocument();
    expect(
      screen.getByText(/\+91\*\*\*\*\*\*0003, submitted, submitted not yet/),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/submitted to under review \(ASSIGNED\), by staff/),
    ).toBeInTheDocument();
    expect(screen.getByText(/Claimant replied .* 1 file: Here is the bill/)).toBeInTheDocument();
    expect(screen.getByText(/Appeal .* \(open\): Please look again/)).toBeInTheDocument();
    expect(screen.queryByText("Claimant's note")).toBeNull();
  });

  it("takes an untaken case and reads it again", async () => {
    api.readCase.mockResolvedValueOnce({
      status: "done",
      value: aCase((found) => (found.case.assignee = null)),
    });
    await renderPage();
    expect(screen.getByText("No one")).toBeInTheDocument();
    await click("Take case");
    expect(api.takeCase).toHaveBeenCalledWith("case-1", false);
    expect(api.readCase).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("button", { name: "Record decision" })).toBeInTheDocument();
  });

  it("takes over a case another reviewer holds, and explains a refusal", async () => {
    api.readCase.mockResolvedValue({
      status: "done",
      value: aCase((found) => (found.case.assignee = { id: "user-2", isMe: false })),
    });
    api.takeCase.mockResolvedValue({ status: "refused", refusal: "taken" });
    await renderPage();
    expect(screen.getByText("Another reviewer")).toBeInTheDocument();
    await click("Take over from the current reviewer");
    expect(api.takeCase).toHaveBeenCalledWith("case-1", true);
    expect(screen.getByRole("alert")).toBeInTheDocument();
  });

  it("decides with the claim version read, then shows it saved", async () => {
    await renderPage();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    await click("Record decision");
    expect(api.decide).toHaveBeenCalledWith(
      "case-1",
      3,
      expect.objectContaining({ decision: "APPROVE" }),
    );
    expect(screen.getByRole("status")).toHaveTextContent("The decision was saved.");
  });

  it("clears an old refusal when the case is read again", async () => {
    api.readCase.mockResolvedValue({
      status: "done",
      value: aCase((found) => (found.case.assignee = null)),
    });
    api.takeCase.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await click("Take case");
    expect(screen.getByRole("alert")).toBeInTheDocument();
    await click("Take case");
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("explains a refused decision", async () => {
    api.decide.mockResolvedValue({ status: "refused", refusal: "changed" });
    await renderPage();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    await click("Record decision");
    expect(screen.getByRole("alert")).toBeInTheDocument();
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("reloads the case when the claim changed under a decision", async () => {
    // 412: the reviewer decides again on the version they now see.
    api.decide.mockResolvedValue({ status: "refused", refusal: "changed" });
    await renderPage();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    await click("Record decision");
    await click("Reload the case");
    expect(api.readCase).toHaveBeenCalledTimes(2);
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("offers the appeal decisions on an appeal", async () => {
    api.readCase.mockResolvedValue({
      status: "done",
      value: aCase((found) => (found.case.queue = "APPEAL")),
    });
    await renderPage();
    expect(screen.getByLabelText("Deny the appeal")).toBeInTheDocument();
  });

  it("offers no action on a closed case", async () => {
    api.readCase.mockResolvedValue({
      status: "done",
      value: aCase((found) => (found.case.status = "DECIDED")),
    });
    await renderPage();
    expect(screen.queryByRole("button", { name: "Record decision" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Take case" })).toBeNull();
  });

  it("ignores a case that comes after leaving", async () => {
    let finish: (value: Outcome<VerificationCase>) => void = () => {};
    api.readCase.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    const { unmount } = render(<VerificationCasePage />);
    unmount();
    await act(async () => finish({ status: "done", value: aCase() }));
    expect(screen.queryByText("Sri Lakshmi Stores")).toBeNull();
  });
});
