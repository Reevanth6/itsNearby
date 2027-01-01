import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aCase, summaryItem } from "@/components/admin/verification/fixtures";
import type { Session } from "@/lib/auth";
import type { CaseSummary, Decision, Outcome, VerificationCase } from "@/lib/verification-api";
import VerificationCasePage from "./page";

// SCR-AD-03: what a platform admin decides, and what a moderator is told (BUG-031, BUG-034).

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
  deleteEvidence: vi.fn<() => Promise<Outcome<VerificationCase>>>(),
  SHOWS_AADHAAR: "SHOWS_AADHAAR",
  escalate: vi.fn<() => Promise<Outcome<VerificationCase>>>(),
  linkClaim: vi.fn<() => Promise<Outcome<VerificationCase>>>(),
}));
vi.mock("@/lib/verification-api", () => api);

const staff = vi.hoisted(() => ({ mayActAsPlatformAdmin: vi.fn<() => Promise<boolean>>() }));
vi.mock("@/lib/enforcement-api", () => staff);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

beforeEach(() => {
  auth.session = moderator;
  staff.mayActAsPlatformAdmin.mockReset().mockResolvedValue(true);
  api.readCase.mockReset().mockResolvedValue({ status: "done", value: aCase() });
  api.takeCase.mockReset().mockResolvedValue({ status: "done", value: summaryItem });
  api.decide.mockReset().mockResolvedValue({ status: "done", value: aCase() });
  api.escalate.mockReset().mockResolvedValue({ status: "done", value: aCase() });
  api.linkClaim.mockReset().mockResolvedValue({ status: "done", value: aCase() });
});

const listing = {
  businessId: "business-2",
  name: "Lakshmi Stores",
  localityName: "Jayanagar",
  matchScore: "HIGH",
  claimable: true,
};

async function renderPage() {
  return act(async () => render(<VerificationCasePage />));
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

describe("VerificationCasePage, beyond the standard queue", () => {
  it("BUG-031: after an appeal is upheld, reviews the claim as any other", async () => {
    const onAppeal = (status: string) =>
      aCase((found) => {
        found.case.queue = "APPEAL";
        found.claim.status = status;
      });
    api.readCase.mockResolvedValueOnce({ status: "done", value: onAppeal("APPEALED") });
    api.readCase.mockResolvedValue({ status: "done", value: onAppeal("IN_REVIEW") });
    await renderPage();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "NEW_EVIDENCE" } });
    await click("Record decision");
    expect(api.decide.mock.calls[0]?.[2]).toMatchObject({ decision: "UPHOLD" });
    expect(screen.getByLabelText("Approve")).toBeChecked();
    expect(screen.queryByLabelText("Deny the appeal")).toBeNull();
    fireEvent.change(screen.getByLabelText("Reason"), { target: { value: "DOCUMENTS_VERIFIED" } });
    await click("Record decision");
    expect(api.decide.mock.calls[1]?.[2]).toMatchObject({ decision: "APPROVE" });
  });

  describe("a case that this admin can't decide (BUG-040, J10)", () => {
    const barred = (decisionBar: string | null | undefined, isMine: boolean, status = "OPEN") =>
      api.readCase.mockResolvedValue({
        status: "done",
        value: aCase((found) => {
          found.case.queue = "APPEAL";
          found.case.status = status;
          found.claim.status = "APPEALED";
          found.case.decisionBar = decisionBar;
          if (!isMine) found.case.assignee = null;
          found.linkCandidates = [listing];
        }),
      });
    const takesOrDecides = () =>
      screen.queryByRole("button", { name: /^(Take case|Record decision|Link the claim)$/ });

    it.each([
      ["DECIDED_BEFORE", "You decided this claim, so another Platform Admin reviews its appeal."],
      ["LINKED", "You linked this claim to its listing, so another reviewer decides it."],
      ["A_NEWER_REASON", "Another reviewer decides this case."],
    ])("says why (%s), and offers neither to take it nor a decision", async (bar, words) => {
      for (const isMine of [false, true]) {
        barred(bar, isMine);
        const { unmount } = await renderPage();

        expect(screen.getByText(words)).toBeVisible();
        expect(takesOrDecides()).toBeNull();
        unmount();
      }
    });

    // An API of the release before doesn't say it.
    it.each([null, undefined])("offers it to anyone else (%s)", async (bar) => {
      barred(bar, false);
      await renderPage();

      expect(screen.getByRole("button", { name: "Take case" })).toBeVisible();
      expect(screen.queryByText(/another/i)).toBeNull();
    });

    it("says nothing of it once the case is closed, nor to a moderator", async () => {
      barred("DECIDED_BEFORE", false, "CLOSED");
      const { unmount } = await renderPage();
      expect(screen.queryByText(/another Platform Admin/)).toBeNull();
      unmount();

      staff.mayActAsPlatformAdmin.mockResolvedValue(false);
      barred("DECIDED_BEFORE", false);
      await renderPage();
      expect(screen.queryByText(/another Platform Admin/)).toBeNull();
      expect(screen.getByText(/Only a Platform Admin takes and decides/)).toBeVisible();
    });
  });

  describe("a case only a platform admin decides (BUG-034, API-90.4)", () => {
    const inQueue = (queue: string, isMine: boolean) =>
      api.readCase.mockResolvedValue({
        status: "done",
        value: aCase((found) => {
          found.case.queue = queue;
          if (!isMine) found.case.assignee = null;
          found.linkCandidates = [listing];
        }),
      });

    it.each([
      ["APPEAL", "Appeal"],
      ["HIGH_RISK", "High risk"],
      ["CONFLICT", "Conflict"],
    ])("in %s, tells a moderator so and offers nothing", async (queue, label) => {
      staff.mayActAsPlatformAdmin.mockResolvedValue(false);
      inQueue(queue, false);
      await renderPage();
      expect(
        screen.getByText(`Only a Platform Admin takes and decides cases in this queue (${label}).`),
      ).toBeVisible();
      expect(screen.queryByRole("button", { name: "Take case" })).toBeNull();
      expect(screen.queryByRole("button", { name: "Link the claim" })).toBeNull();
    });

    it("offers a moderator no form on one they took before", async () => {
      staff.mayActAsPlatformAdmin.mockResolvedValue(false);
      inQueue("HIGH_RISK", true);
      await renderPage();
      expect(screen.queryByRole("button", { name: "Record decision" })).toBeNull();
    });

    it("offers an admin what a moderator has in the standard queue", async () => {
      inQueue("HIGH_RISK", false);
      await renderPage();
      expect(screen.getByRole("button", { name: "Take case" })).toBeVisible();
      expect(screen.getByRole("button", { name: "Link the claim" })).toBeVisible();
      expect(screen.queryByText(/Only a Platform Admin/)).toBeNull();
    });

    it("offers nothing until it is known, and drops an answer after leaving", async () => {
      let answer: (may: boolean) => void = () => {};
      staff.mayActAsPlatformAdmin.mockReturnValue(new Promise((resolve) => (answer = resolve)));
      inQueue("HIGH_RISK", false);
      const view = await act(async () => render(<VerificationCasePage />));
      expect(screen.queryByRole("button", { name: "Take case" })).toBeNull();
      expect(screen.queryByText(/Only a Platform Admin/)).toBeNull();
      view.unmount();
      await act(async () => answer(true));
    });

    it("a standard case doesn't wait for who they are", async () => {
      staff.mayActAsPlatformAdmin.mockReturnValue(new Promise(() => {}));
      await renderPage();
      expect(screen.getByRole("button", { name: "Record decision" })).toBeVisible();
    });

    it("asks again when another person signs in on the open page", async () => {
      inQueue("HIGH_RISK", false);
      const view = await act(async () => render(<VerificationCasePage />));
      expect(screen.getByRole("button", { name: "Take case" })).toBeVisible();
      staff.mayActAsPlatformAdmin.mockResolvedValue(false);
      auth.session = { ...moderator, user: { ...moderator.user, id: "user-2" } } as Session;
      await act(async () => view.rerender(<VerificationCasePage />));
      expect(screen.queryByRole("button", { name: "Take case" })).toBeNull();
      expect(screen.getByText(/Only a Platform Admin/)).toBeVisible();
    });
  });
});
