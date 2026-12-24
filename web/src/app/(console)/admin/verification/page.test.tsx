import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { summaryItem } from "@/components/admin/verification/fixtures";
import type { Session } from "@/lib/auth";
import type { CaseFilter, CasePage, Outcome, QueueSummary } from "@/lib/verification-api";
import VerificationQueuePage from "./page";

// SCR-AD-01/02 (ST-052 slice 3): open cases per queue and SLA state, then the cases to take.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const api = vi.hoisted(() => ({
  readSummary: vi.fn<() => Promise<Outcome<QueueSummary>>>(),
  listCases: vi.fn<(filter: CaseFilter, cursor: string | null) => Promise<Outcome<CasePage>>>(),
}));
vi.mock("@/lib/verification-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};
const summary: QueueSummary = {
  queues: [{ queue: "STANDARD", onTrack: 4, dueSoon: 2, breached: 1, unassigned: 3 }],
};

beforeEach(() => {
  auth.session = moderator;
  api.readSummary.mockReset().mockResolvedValue({ status: "done", value: summary });
  api.listCases
    .mockReset()
    .mockResolvedValue({ status: "done", value: { items: [summaryItem], nextCursor: null } });
});

async function renderPage() {
  await act(async () => {
    render(<VerificationQueuePage />);
  });
}

describe("VerificationQueuePage", () => {
  it("waits for the session", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByText("Loading…")).toBeInTheDocument();
    expect(api.readSummary).not.toHaveBeenCalled();
  });

  it("asks a guest to sign in", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("verification"),
    );
  });

  it("shows the counts and the cases", async () => {
    await renderPage();
    expect(screen.getByRole("rowheader", { name: "Standard" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Sri Lakshmi Stores" })).toHaveAttribute(
      "href",
      "/admin/verification/case-1",
    );
    expect(screen.getByText("No one")).toBeInTheDocument();
  });

  it("adds the queues up, with a colour only where something waits (ST-097 slice 6)", async () => {
    api.readSummary.mockResolvedValue({
      status: "done",
      value: {
        queues: [
          { queue: "STANDARD", onTrack: 4, dueSoon: 2, breached: 0, unassigned: 3 },
          { queue: "APPEAL", onTrack: 1, dueSoon: 0, breached: 0, unassigned: 1 },
        ],
      },
    });
    await renderPage();

    const totals = [...document.querySelectorAll(".totals > div")];
    expect(totals.map((total) => total.textContent)).toEqual([
      "On track5",
      "Due soon2",
      "Overdue0",
      "Not taken4",
    ]);
    expect(totals.map((total) => total.className)).toEqual(["ON_TRACK", "DUE_SOON", "", ""]);
  });

  it("shows who holds a case, rival claims and the empty list", async () => {
    api.listCases.mockResolvedValue({
      status: "done",
      value: {
        items: [
          { ...summaryItem, assignee: { id: "user-1", isMe: true }, hasConflict: true },
          { ...summaryItem, caseId: "case-2", assignee: { id: "user-2", isMe: false } },
        ],
        nextCursor: null,
      },
    });
    await renderPage();
    expect(screen.getByText("You")).toBeInTheDocument();
    expect(screen.getByText("Another reviewer")).toBeInTheDocument();
    expect(screen.getByText(/rival claims/)).toBeInTheDocument();

    api.listCases.mockResolvedValue({ status: "done", value: { items: [], nextCursor: null } });
    await act(async () => {
      fireEvent.change(screen.getByLabelText("Taken by"), { target: { value: "none" } });
    });
    expect(api.listCases).toHaveBeenLastCalledWith({ queue: "", assignee: "none" }, null);
    expect(screen.getByText("No cases match.")).toBeInTheDocument();
  });

  it("says when no case is open", async () => {
    api.readSummary.mockResolvedValue({ status: "done", value: { queues: [] } });
    await renderPage();
    expect(screen.getByText("No open cases.")).toBeInTheDocument();
  });

  it("filters by queue", async () => {
    await renderPage();
    await act(async () => {
      fireEvent.change(screen.getByLabelText("Queue"), { target: { value: "APPEAL" } });
    });
    expect(api.listCases).toHaveBeenLastCalledWith({ queue: "APPEAL", assignee: "" }, null);
    expect(
      fireEvent.submit(screen.getByLabelText("Queue").closest("form") as HTMLFormElement),
    ).toBe(false);
  });

  it("loads more cases by cursor, and explains a refusal on the way", async () => {
    api.listCases.mockResolvedValueOnce({
      status: "done",
      value: { items: [summaryItem], nextCursor: "next" },
    });
    api.listCases.mockResolvedValueOnce({
      status: "done",
      value: {
        items: [{ ...summaryItem, caseId: "case-2", businessName: "Ravi Hardware" }],
        nextCursor: "again",
      },
    });
    await renderPage();
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Show more" })));
    expect(api.listCases).toHaveBeenLastCalledWith({ queue: "", assignee: "" }, "next");
    expect(screen.getByRole("link", { name: "Ravi Hardware" })).toBeInTheDocument();

    api.listCases.mockResolvedValueOnce({ status: "refused", refusal: "too-many" });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Show more" })));
    expect(screen.getAllByRole("alert")).toHaveLength(1);
    expect(screen.getByRole("link", { name: "Ravi Hardware" })).toBeInTheDocument();
    expect(api.listCases).toHaveBeenLastCalledWith({ queue: "", assignee: "" }, "again");

    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Show more" })));
    expect(screen.queryAllByRole("alert")).toHaveLength(0);
  });

  it("drops a page of the old filter that comes after the filter changed", async () => {
    // CS-40: "Show more" was sent for all queues; the reviewer then picked the appeal queue.
    api.listCases.mockResolvedValueOnce({
      status: "done",
      value: { items: [summaryItem], nextCursor: "next" },
    });
    await renderPage();
    let finishMore: (value: Outcome<CasePage>) => void = () => {};
    api.listCases.mockReturnValueOnce(new Promise((resolve) => (finishMore = resolve)));
    fireEvent.click(screen.getByRole("button", { name: "Show more" }));
    api.listCases.mockResolvedValueOnce({
      status: "done",
      value: {
        items: [{ ...summaryItem, caseId: "case-3", businessName: "Appeal Stores" }],
        nextCursor: null,
      },
    });
    await act(async () =>
      fireEvent.change(screen.getByLabelText("Queue"), { target: { value: "APPEAL" } }),
    );
    await act(async () =>
      finishMore({
        status: "done",
        value: {
          items: [{ ...summaryItem, caseId: "case-2", businessName: "Old Filter Hardware" }],
          nextCursor: null,
        },
      }),
    );

    expect(screen.getByRole("link", { name: "Appeal Stores" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Old Filter Hardware" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Sri Lakshmi Stores" })).toBeNull();
  });

  it("explains refusals of both reads", async () => {
    api.readSummary.mockResolvedValue({ status: "refused", refusal: "factor-required" });
    api.listCases.mockResolvedValue({ status: "refused", refusal: "forbidden" });
    await renderPage();
    expect(screen.getByRole("link", { name: "Enter your authenticator code" })).toBeInTheDocument();
    expect(screen.getAllByRole("alert")).toHaveLength(2);
  });

  it("ignores answers that come after leaving", async () => {
    let finish: (value: Outcome<QueueSummary>) => void = () => {};
    api.readSummary.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    let finishList: (value: Outcome<CasePage>) => void = () => {};
    api.listCases.mockReturnValue(new Promise((resolve) => (finishList = resolve)));
    const { unmount } = render(<VerificationQueuePage />);
    unmount();
    await act(async () => {
      finish({ status: "done", value: summary });
      finishList({ status: "done", value: { items: [], nextCursor: null } });
    });
    expect(screen.queryByText("Standard")).toBeNull();
  });
});
