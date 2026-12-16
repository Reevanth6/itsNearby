import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aSummary } from "@/components/admin/grievances/fixtures";
import type { Session } from "@/lib/auth";
import type { GrievanceFilter, GrievanceOutcome, GrievancePage } from "@/lib/grievance-admin-api";
import GrievanceQueuePage from "./page";

// API-90.21, OPS-01.7 (ST-080 slice 3b): the grievance queue.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const api = vi.hoisted(() => ({
  listGrievances:
    vi.fn<
      (filter: GrievanceFilter, cursor: string | null) => Promise<GrievanceOutcome<GrievancePage>>
    >(),
}));
vi.mock("@/lib/grievance-admin-api", () => api);

const staff: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

const tickets = [
  aSummary(),
  aSummary({
    id: "grievance-2",
    ticketNumber: "GRV-2026-000002",
    status: "IN_PROGRESS",
    acknowledgeSla: null,
    resolveSla: "BREACHED",
    assignedTo: "user-1",
  }),
  aSummary({ id: "grievance-3", ticketNumber: "GRV-2026-000003", assignedTo: "user-2" }),
];

beforeEach(() => {
  auth.session = staff;
  api.listGrievances
    .mockReset()
    .mockResolvedValue({ status: "done", value: { items: tickets, nextCursor: null } });
});

async function renderPage() {
  await act(async () => {
    render(<GrievanceQueuePage />);
  });
}

describe("GrievanceQueuePage", () => {
  it("waits for the session, and asks a guest to sign in", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByText("Loading…")).toBeInTheDocument();
    expect(auth.restoreSession).toHaveBeenCalled();

    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("grievances"),
    );
    expect(api.listGrievances).not.toHaveBeenCalled();
  });

  it("shows loading until the list comes", async () => {
    api.listGrievances.mockReturnValue(new Promise(() => {}));
    await renderPage();
    expect(screen.getByText("Loading tickets…")).toBeInTheDocument();
  });

  it("lists each ticket with the due date that matters and who has it", async () => {
    await renderPage();
    const rows = screen.getAllByRole("row");
    expect(rows[1]).toHaveTextContent("GRV-2026-000001ContentReceivedAcknowledge by");
    expect(rows[1]).toHaveTextContent("(on track)No one");
    expect(rows[2]).toHaveTextContent("Resolve by");
    expect(rows[2]).toHaveTextContent("(overdue)You");
    expect(rows[3]).toHaveTextContent("Another staff member");
    expect(screen.getByRole("link", { name: "GRV-2026-000002" })).toHaveAttribute(
      "href",
      "/admin/grievances/grievance-2",
    );
  });

  it("filters by status and by overdue", async () => {
    await renderPage();
    await act(async () =>
      fireEvent.change(screen.getByLabelText("Status"), { target: { value: "RESOLVED" } }),
    );
    expect(api.listGrievances).toHaveBeenLastCalledWith(
      { status: "RESOLVED", isBreachedOnly: false },
      null,
    );
    await act(async () => fireEvent.click(screen.getByLabelText("Overdue only")));
    expect(api.listGrievances).toHaveBeenLastCalledWith(
      { status: "RESOLVED", isBreachedOnly: true },
      null,
    );
    fireEvent.submit(screen.getByLabelText("Status").closest("form") as HTMLFormElement);
  });

  it("says when nothing matches, and explains a refused list", async () => {
    api.listGrievances.mockResolvedValueOnce({
      status: "done",
      value: { items: [], nextCursor: null },
    });
    await renderPage();
    expect(screen.getByText("No tickets match.")).toBeInTheDocument();

    api.listGrievances.mockResolvedValueOnce({ status: "refused", refusal: "forbidden" });
    await act(async () => fireEvent.click(screen.getByLabelText("Overdue only")));
    expect(screen.getByRole("alert")).toHaveTextContent("You don't have the role for this.");
  });

  it("shows more, and explains a refused next page", async () => {
    api.listGrievances.mockResolvedValueOnce({
      status: "done",
      value: { items: [tickets[0]], nextCursor: "next" },
    });
    await renderPage();
    let answer: (value: GrievanceOutcome<GrievancePage>) => void = () => {};
    api.listGrievances.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Show more" })));
    expect(screen.getByRole("button", { name: "Loading…" })).toBeDisabled();
    expect(api.listGrievances).toHaveBeenLastCalledWith(
      { status: "", isBreachedOnly: false },
      "next",
    );
    await act(async () =>
      answer({ status: "done", value: { items: [tickets[1]], nextCursor: "after" } }),
    );
    expect(screen.getAllByRole("row")).toHaveLength(3);

    api.listGrievances.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Show more" })));
    expect(screen.getByRole("alert")).toHaveTextContent("The service isn't answering.");
    expect(screen.getAllByRole("row")).toHaveLength(3);
    expect(screen.getByRole("button", { name: "Show more" })).toBeEnabled();
  });

  it("drops a late next page once the filter has changed", async () => {
    api.listGrievances.mockResolvedValueOnce({
      status: "done",
      value: { items: [tickets[0]], nextCursor: "next" },
    });
    await renderPage();
    let answer: (value: GrievanceOutcome<GrievancePage>) => void = () => {};
    api.listGrievances.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Show more" })));
    api.listGrievances.mockResolvedValueOnce({
      status: "done",
      value: { items: [], nextCursor: null },
    });
    await act(async () => fireEvent.click(screen.getByLabelText("Overdue only")));
    await act(async () =>
      answer({ status: "done", value: { items: [tickets[2]], nextCursor: null } }),
    );
    expect(screen.queryByText("GRV-2026-000003")).not.toBeInTheDocument();
  });

  it("drops a late list once the filter has changed", async () => {
    let answer: (value: GrievanceOutcome<GrievancePage>) => void = () => {};
    api.listGrievances.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await renderPage();
    api.listGrievances.mockResolvedValueOnce({
      status: "done",
      value: { items: [], nextCursor: null },
    });
    await act(async () => fireEvent.click(screen.getByLabelText("Overdue only")));
    await act(async () =>
      answer({ status: "done", value: { items: [tickets[2]], nextCursor: null } }),
    );
    expect(screen.queryByText("GRV-2026-000003")).not.toBeInTheDocument();
  });
});
