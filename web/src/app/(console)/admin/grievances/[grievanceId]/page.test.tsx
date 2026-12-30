import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aGrievance } from "@/components/admin/grievances/fixtures";
import type { Session } from "@/lib/auth";
import type {
  GrievanceContact,
  GrievanceDecision,
  GrievanceOutcome,
  StaffGrievance,
} from "@/lib/grievance-admin-api";
import GrievancePage from "./page";

// OPS-01.7, LEG-01 (ST-080 slice 3b): one ticket, taking it, acknowledging it, the contact reveal
// and the decision.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ grievanceId: "grievance-1" }));
vi.mock("next/navigation", () => ({ useParams: () => route }));

type Answer = Promise<GrievanceOutcome<StaffGrievance>>;
const api = vi.hoisted(() => ({
  readGrievance: vi.fn<(id: string) => Answer>(),
  takeGrievance: vi.fn<(id: string, version: number, reassign: boolean) => Answer>(),
  acknowledgeGrievance: vi.fn<(id: string, version: number) => Answer>(),
  decideGrievance: vi.fn<(id: string, version: number, decision: GrievanceDecision) => Answer>(),
  revealContact:
    vi.fn<(id: string, reason: string) => Promise<GrievanceOutcome<GrievanceContact>>>(),
}));
vi.mock("@/lib/grievance-admin-api", async (importOriginal) => ({
  REASONS_BY_OUTCOME: (await importOriginal<typeof import("@/lib/grievance-admin-api")>())
    .REASONS_BY_OUTCOME,
  ...api,
}));

const staff: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

const done = (value: StaffGrievance) => ({ status: "done" as const, value });
/** A ticket the signed-in staff member holds: only they may reveal its contacts (DEC-048). */
const held = (overrides: Partial<StaffGrievance> = {}) =>
  done(aGrievance(overrides, { assignedTo: "user-1" }));

beforeEach(() => {
  auth.session = staff;
  route.grievanceId = "grievance-1";
  api.readGrievance.mockReset().mockResolvedValue(done(aGrievance()));
  api.takeGrievance.mockReset().mockResolvedValue(done(aGrievance()));
  api.acknowledgeGrievance.mockReset().mockResolvedValue(done(aGrievance()));
  api.decideGrievance.mockReset().mockResolvedValue(done(aGrievance()));
  api.revealContact
    .mockReset()
    .mockResolvedValue({ status: "done", value: { email: "a@example.com", phone: null } });
});

async function renderPage() {
  let result: ReturnType<typeof render> | undefined;
  await act(async () => {
    result = render(<GrievancePage />);
  });
  return result as ReturnType<typeof render>;
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

describe("GrievancePage", () => {
  it("waits for the session, then for the ticket", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByText("Loading…")).toBeInTheDocument();

    auth.session = staff;
    api.readGrievance.mockReturnValue(new Promise(() => {}));
    await renderPage();
    expect(screen.getByText("Loading the ticket…")).toBeInTheDocument();
  });

  it("asks a guest to sign in and come back", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("grievance-1"),
    );
  });

  it("offers to try again when the ticket could not be read", async () => {
    api.readGrievance.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    expect(screen.getByRole("link", { name: "Back to the queue" })).toBeInTheDocument();
    await click("Try again");
    expect(screen.getByRole("heading", { name: "Ticket GRV-2026-000001" })).toBeInTheDocument();
  });

  it("shows a new ticket: its facts, masked contacts and history", async () => {
    await renderPage();
    const facts = screen.getByText("Status").closest("dl") as HTMLElement;
    expect(facts).toHaveTextContent("StatusReceived");
    expect(facts).toHaveTextContent(", by a guest");
    expect(facts).toHaveTextContent("Acknowledge by");
    expect(facts).toHaveTextContent("Taken byNo one");
    expect(facts).toHaveTextContent("AboutBusiness business-9");
    expect(facts).toHaveTextContent("The listing shows my home address.");
    expect(facts).toHaveTextContent("a***@example.com, +91******0001");
    expect(screen.getByRole("listitem")).toHaveTextContent(/: Received$/);
    expect(screen.getByRole("button", { name: "Take ticket" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Acknowledge" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save the decision" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Show contact details" })).not.toBeInTheDocument();
  });

  it("shows a decided ticket and offers no action but the reveal", async () => {
    api.readGrievance.mockResolvedValue(
      done(
        aGrievance(
          {
            isRaisedBySignedInUser: true,
            targetType: null,
            maskedPhone: null,
            reasonCode: "CONTENT_REMOVED",
            outcomeNote: "The photo was removed.",
            linkedModerationCaseId: "case-7",
            history: [
              {
                fromStatus: null,
                toStatus: "RECEIVED",
                actorUserId: null,
                at: "2026-12-15T04:30:00Z",
              },
              {
                fromStatus: "IN_PROGRESS",
                toStatus: "RESOLVED",
                actorUserId: "user-1",
                at: "2026-12-16T04:30:00Z",
              },
            ],
          },
          { status: "RESOLVED", acknowledgeSla: null, resolveSla: "MET", assignedTo: "user-1" },
        ),
      ),
    );
    await renderPage();
    expect(screen.getByText(", by a signed-in user", { exact: false })).toBeInTheDocument();
    expect(screen.queryByText("Acknowledge by")).not.toBeInTheDocument();
    // BUG-062: worded and coloured as in the queue, and as a claim's state is.
    expect(screen.getByText("Met")).toHaveClass("state", "good");
    expect(screen.queryByText("About")).not.toBeInTheDocument();
    expect(screen.getByText("Content removed: The photo was removed.")).toBeInTheDocument();
    expect(screen.getByText("case-7")).toBeInTheDocument();
    expect(screen.getAllByRole("listitem")[1]).toHaveTextContent(
      "In progress to Resolved, by staff",
    );
    expect(screen.getByText("You")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Take|Acknowledge|Save/ })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Show contact details" })).toBeInTheDocument();
  });

  it("shows a decision with no note, a ticket without contacts and one whose data is gone", async () => {
    api.readGrievance.mockResolvedValue(
      held({ maskedEmail: null, maskedPhone: null, reasonCode: "DUPLICATE" }),
    );
    const view = await renderPage();
    expect(screen.getByText("None given")).toBeInTheDocument();
    expect(screen.getByText("Duplicate of another ticket")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Show contact details" })).not.toBeInTheDocument();
    view.unmount();

    api.readGrievance.mockResolvedValue(held({ description: null, isPersonalDataRemoved: true }));
    await renderPage();
    expect(screen.getByText("Deleted under the retention rules")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Show contact details" })).not.toBeInTheDocument();
  });

  it("takes a free ticket, and reloads it", async () => {
    await renderPage();
    await click("Take ticket");
    expect(api.takeGrievance).toHaveBeenCalledWith("grievance-1", 3, false);
    expect(screen.getByRole("status")).toHaveTextContent("The ticket is yours.");
    expect(api.readGrievance).toHaveBeenCalledTimes(2);
  });

  it("takes over a colleague's ticket, and offers no other action on it", async () => {
    api.readGrievance.mockResolvedValue(done(aGrievance({}, { assignedTo: "user-2" })));
    await renderPage();
    expect(screen.getByText("Another staff member")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Acknowledge" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Save the decision" })).not.toBeInTheDocument();
    await click("Take over from the current holder");
    expect(api.takeGrievance).toHaveBeenCalledWith("grievance-1", 3, true);
  });

  it("acknowledges a ticket, and explains a refusal", async () => {
    await renderPage();
    await click("Acknowledge");
    expect(api.acknowledgeGrievance).toHaveBeenCalledWith("grievance-1", 3);
    expect(screen.getByRole("status")).toHaveTextContent("The ticket was acknowledged.");

    api.acknowledgeGrievance.mockResolvedValueOnce({ status: "refused", refusal: "changed" });
    await click("Acknowledge");
    expect(screen.getByRole("alert")).toHaveTextContent("The ticket changed since you opened it.");
    await click("Reload the ticket");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("does nothing on a second click while an action is on its way", async () => {
    api.acknowledgeGrievance.mockReturnValue(new Promise(() => {}));
    await renderPage();
    await click("Acknowledge");
    await click("Acknowledge");
    await click("Take ticket");
    expect(api.acknowledgeGrievance).toHaveBeenCalledTimes(1);
    expect(api.takeGrievance).not.toHaveBeenCalled();
  });

  it("decides the ticket with the version it read", async () => {
    await renderPage();
    fireEvent.change(screen.getByLabelText("Note to the complainant"), {
      target: { value: "We removed the address." },
    });
    await click("Save the decision");
    expect(api.decideGrievance).toHaveBeenCalledWith("grievance-1", 3, {
      outcome: "RESOLVED",
      reasonCode: "CONTENT_REMOVED",
      note: "We removed the address.",
      linkedModerationCaseId: "",
    });
    expect(screen.getByRole("status")).toHaveTextContent("The decision was saved.");
  });

  it("reveals the contacts with a reason, and explains a refused reveal", async () => {
    api.readGrievance.mockResolvedValue(held());
    await renderPage();
    const reason = screen.getByLabelText(/Why you need them/);
    fireEvent.change(reason, { target: { value: "To call them back." } });
    api.revealContact.mockResolvedValueOnce({ status: "refused", refusal: "too-many" });
    await click("Show contact details");
    expect(screen.getByRole("alert")).toHaveTextContent("You've revealed a lot of contacts");

    await click("Show contact details");
    expect(api.revealContact).toHaveBeenLastCalledWith("grievance-1", "To call them back.");
    expect(screen.getByText("a@example.com")).toBeInTheDocument();
  });

  it("forgets the revealed contacts when another ticket opens", async () => {
    api.readGrievance.mockResolvedValue(held());
    const view = await renderPage();
    fireEvent.change(screen.getByLabelText(/Why you need them/), {
      target: { value: "To call them back." },
    });
    await click("Show contact details");
    route.grievanceId = "grievance-2";
    await act(async () => view.rerender(<GrievancePage />));
    expect(screen.queryByText("a@example.com")).not.toBeInTheDocument();
    expect(api.readGrievance).toHaveBeenLastCalledWith("grievance-2");
  });

  it("drops a late read once another ticket opens", async () => {
    let answer: (value: GrievanceOutcome<StaffGrievance>) => void = () => {};
    api.readGrievance.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    route.grievanceId = "grievance-2";
    await act(async () => view.rerender(<GrievancePage />));
    await act(async () => answer(done(aGrievance({}, { ticketNumber: "GRV-OLD" }))));
    expect(screen.queryByText("Ticket GRV-OLD")).not.toBeInTheDocument();
  });

  it("drops a late reveal or action once another ticket opens (S-7)", async () => {
    let reveal: (value: GrievanceOutcome<GrievanceContact>) => void = () => {};
    api.revealContact.mockReturnValueOnce(new Promise((resolve) => (reveal = resolve)));
    api.readGrievance.mockResolvedValueOnce(held());
    const view = await renderPage();
    fireEvent.change(screen.getByLabelText(/Why you need them/), {
      target: { value: "To call them back." },
    });
    await click("Show contact details");
    route.grievanceId = "grievance-2";
    await act(async () => view.rerender(<GrievancePage />));
    await act(async () => {
      reveal({ status: "done", value: { email: "a@example.com", phone: null } });
    });
    expect(screen.queryByText("a@example.com")).not.toBeInTheDocument();
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Take ticket" })).toHaveAttribute(
      "aria-disabled",
      "false",
    );
  });

  it("drops a late action once another ticket opens", async () => {
    let taken: (value: GrievanceOutcome<StaffGrievance>) => void = () => {};
    api.takeGrievance.mockReturnValueOnce(new Promise((resolve) => (taken = resolve)));
    const view = await renderPage();
    await click("Take ticket");
    route.grievanceId = "grievance-2";
    await act(async () => view.rerender(<GrievancePage />));
    await act(async () => taken(done(aGrievance())));
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    expect(api.readGrievance).toHaveBeenCalledTimes(2);
  });
});
