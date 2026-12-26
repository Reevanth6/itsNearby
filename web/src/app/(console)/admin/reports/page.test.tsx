import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aReportSummary } from "@/components/admin/reports/fixtures";
import type { Session } from "@/lib/auth";
import type {
  ReportCounts,
  ReportOutcome,
  ReportPage,
  ReportSummary,
  ReportView,
} from "@/lib/report-admin-api";
import ReportsPage from "./page";

// AD-06, the part R0 needs (ST-071 design §6, DEC-093): what needs staff, what is with the shops.

const auth = vi.hoisted(() => ({
  session: null as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const api = vi.hoisted(() => ({
  listReports:
    vi.fn<(view: ReportView, cursor: string | null) => Promise<ReportOutcome<ReportPage>>>(),
  countReports: vi.fn<() => Promise<ReportOutcome<ReportCounts>>>(),
}));
vi.mock("@/lib/report-admin-api", () => ({
  REPORT_VIEWS: ["STAFF", "SHOP", "CLOSED"],
  ...api,
}));

const staff: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};
const page = (items: ReportSummary[], nextCursor: string | null = null) => ({
  status: "done" as const,
  value: { items, nextCursor },
});
const renderPage = () => act(async () => render(<ReportsPage />));
const press = (name: string | RegExp) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));
const rows = () => screen.getAllByRole("row").slice(1);

beforeEach(() => {
  auth.session = staff;
  api.listReports.mockReset().mockResolvedValue(page([aReportSummary()]));
  api.countReports.mockReset().mockResolvedValue({ status: "done", value: { staff: 1, shop: 5 } });
});

describe("the reports", () => {
  it("wait for the session, and ask a guest to sign in", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(auth.restoreSession).toHaveBeenCalled();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining("reports"),
    );
    expect(api.listReports).not.toHaveBeenCalled();
  });

  it("show first what needs staff, and why", async () => {
    api.listReports.mockResolvedValue(
      page([
        aReportSummary({ id: "f", reason: "SUSPICIOUS_BEHAVIOR", why: "STAFF_ONLY", people: 1 }),
        aReportSummary({ isOverdue: true, offer: { id: "offer-1", title: "Ceiling fan" } }),
        aReportSummary({ id: "new", reason: "WRONG_COLOUR", why: "WHO_KNOWS", localityName: null }),
      ]),
    );
    await renderPage();
    expect(api.listReports).toHaveBeenCalledWith("STAFF", null);
    expect(screen.getByRole("button", { name: "Needs you (1)" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    const [fraud, phone, unknown] = rows();
    expect(fraud).toHaveTextContent(/May be a fraud.*Ravi Electricals.*1.*the shop isn't told/);
    expect(within(fraud!).getByRole("link")).toHaveAttribute("href", "/admin/reports/f");
    expect(phone).toHaveTextContent(
      /Ravi Electricals: Ceiling fanKoramangala.*3 people say so. The shop says it.*Overdue/,
    );
    // A code this page doesn't know is shown as sent, never dropped.
    expect(unknown).toHaveTextContent(/WRONG_COLOUR.*WHO_KNOWS/);
  });

  it("mark what is due today or tomorrow, by the date in India", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    // 26 December has begun in India, and not yet in UTC.
    vi.setSystemTime(new Date("2026-12-25T19:00:00Z"));
    api.listReports.mockResolvedValue(
      page([
        aReportSummary({ id: "today", dueAt: "2026-12-26T18:00:00Z" }),
        aReportSummary({ id: "tomorrow", dueAt: "2026-12-26T19:00:00Z" }),
        aReportSummary({ id: "later", dueAt: "2026-12-27T19:00:00Z" }),
      ]),
    );
    await renderPage();
    vi.useRealTimers();
    const [today, tomorrow, later] = rows();
    expect(today).toHaveTextContent(/11:30 pm Today$/);
    expect(tomorrow).toHaveTextContent(/12:30 am Tomorrow$/);
    expect(later).toHaveTextContent(/28 Dec 2026, 12:30 am$/);
  });

  it("keep each cell's column with it, for a phone's cards", async () => {
    await renderPage();
    const columnsNow = () => screen.getAllByRole("columnheader").map((head) => head.textContent);
    const cellsNow = () =>
      within(rows()[0]!)
        .getAllByRole("cell")
        .map((cell) => cell.dataset.label);
    for (const [view, state, time] of [
      ["Needs you (1)", "Why it is here", "Look at it by"],
      ["With the shop (5)", "State", "Look at it by"],
      ["Closed", "State", "Closed"],
    ]) {
      await press(view!);
      expect(columnsNow()).toEqual(["What is wrong", "Where", "People", state, time]);
      expect(cellsNow()).toEqual(columnsNow());
    }
  });

  it("show those with the shops, and the closed ones", async () => {
    await renderPage();
    api.listReports.mockResolvedValue(page([aReportSummary({ why: null })]));
    await press("With the shop (5)");
    expect(api.listReports).toHaveBeenLastCalledWith("SHOP", null);
    expect(rows()[0]).toHaveTextContent(/The shop has until 24 Dec 2026/);
    api.listReports.mockResolvedValue(
      page([
        aReportSummary({ why: null, outcome: "SHOP_FIXED", closedAt: "2026-12-25T06:30:00Z" }),
      ]),
    );
    await press("Closed");
    expect(rows()[0]).toHaveTextContent(/The shop says it fixed it.*25 Dec 2026, 12:00 pm$/);
  });

  it("say when there is nothing", async () => {
    api.listReports.mockResolvedValue(page([]));
    api.countReports.mockResolvedValue({ status: "refused", refusal: "unavailable" });
    await renderPage();
    expect(screen.getByText("Nothing needs you now.")).toBeVisible();
    await press("With the shop");
    expect(screen.getByText("No reports here.")).toBeVisible();
  });

  it("show more, and say when that failed", async () => {
    api.listReports.mockResolvedValue(page([aReportSummary()], "next"));
    await renderPage();
    api.listReports.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await press("Show more");
    expect(screen.getByRole("alert")).toHaveTextContent(/isn't answering/);
    api.listReports.mockResolvedValueOnce(page([aReportSummary({ id: "case-2" })]));
    await press("Show more");
    expect(api.listReports).toHaveBeenLastCalledWith("STAFF", "next");
    expect(rows()).toHaveLength(2);
    expect(screen.queryByRole("button", { name: "Show more" })).toBeNull();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("never mix two views: a late page of the one left is dropped", async () => {
    let lateMore: (outcome: ReportOutcome<ReportPage>) => void = () => undefined;
    let lateList: (outcome: ReportOutcome<ReportPage>) => void = () => undefined;
    api.listReports.mockResolvedValue(page([aReportSummary()], "next"));
    await renderPage();
    api.listReports.mockReturnValueOnce(new Promise((resolve) => (lateMore = resolve)));
    await press("Show more");
    api.listReports.mockReturnValueOnce(new Promise((resolve) => (lateList = resolve)));
    await press("With the shop (5)");
    expect(screen.getByText("Loading reports…")).toBeVisible();
    api.listReports.mockResolvedValueOnce(page([aReportSummary({ reason: "WRONG_HOURS" })]));
    await press("Closed");
    await act(async () => {
      lateMore(page([aReportSummary({ id: "late" })]));
      lateList(page([aReportSummary({ id: "later" })]));
    });
    expect(rows()).toHaveLength(1);
    expect(rows()[0]).toHaveTextContent("Opening hours");
  });

  it("say why they can't be shown, and read again", async () => {
    api.listReports.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await press("Try again");
    expect(rows()).toHaveLength(1);
  });
});
