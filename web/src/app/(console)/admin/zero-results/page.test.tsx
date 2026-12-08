import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ReportOutcome, ZeroResultReport } from "@/lib/admin-api";
import type { Session } from "@/lib/auth";
import ZeroResultsPage from "./page";

// DEC-020 part 4 (ST-033): moderators and platform admins see the searches that found nothing; the
// API enforces the roles and the page explains its answer.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const api = vi.hoisted(() => ({
  readZeroResultReport: vi.fn<(range: { from: string; to: string }) => Promise<unknown>>(),
}));
vi.mock("@/lib/admin-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

const report: ZeroResultReport = {
  from: "2026-12-01",
  to: "2026-12-07",
  items: [
    {
      normalizedQuery: "solar inverter",
      localityId: "0193a000-0000-7000-8000-000000000002",
      localityName: "Koramangala",
      searchCount: 9,
      lastSearchedAt: "2026-12-07T04:30:00Z",
    },
    {
      normalizedQuery: "call +#",
      localityId: null,
      localityName: null,
      searchCount: 2,
      lastSearchedAt: "2026-12-06T04:30:00Z",
    },
    {
      normalizedQuery: "kite",
      localityId: "0193a000-0000-7000-8000-000000000099",
      localityName: null,
      searchCount: 1,
      lastSearchedAt: "2026-12-05T04:30:00Z",
    },
  ],
};

async function renderPage() {
  const view = render(<ZeroResultsPage />);
  await act(async () => {});
  return view;
}

function answer(outcome: ReportOutcome): void {
  api.readZeroResultReport.mockResolvedValue(outcome);
}

beforeEach(() => {
  auth.session = moderator;
  api.readZeroResultReport.mockReset();
});

describe("the zero-result report (DEC-020 part 4)", () => {
  it("lists the last 7 days by default, most searched first, with the locality or why there is none", async () => {
    answer({ status: "found", report });

    await renderPage();

    expect(auth.restoreSession).toHaveBeenCalled();
    expect(api.readZeroResultReport).toHaveBeenCalledWith({ from: "", to: "" });
    const table = screen.getByRole("table", {
      name: "Most searched first, 2026-12-01 to 2026-12-07 (Indian days)",
    });
    const rows = within(table)
      .getAllByRole("row")
      .slice(1)
      .map((row) =>
        within(row)
          .getAllByRole("cell")
          .map((cell) => cell.textContent),
      );
    expect(rows.map((row) => row.slice(0, 3))).toEqual([
      ["solar inverter", "Koramangala", "9"],
      ["call +#", "None nearby", "2"],
      ["kite", "No longer listed", "1"],
    ]);
    // Shown in Indian time: 04:30 UTC is 10:00 IST.
    expect(rows[0][3]).toMatch(/7 Dec 2026.*10:00/);
  });

  it("asks for the days chosen", async () => {
    answer({ status: "found", report: { ...report, items: [] } });
    await renderPage();

    fireEvent.change(screen.getByLabelText("From"), { target: { value: "2026-11-01" } });
    fireEvent.change(screen.getByLabelText("To"), { target: { value: "2026-11-30" } });
    fireEvent.click(screen.getByRole("button", { name: "Show" }));
    expect(screen.getByText("Loading…")).toBeVisible();
    await act(async () => {});

    expect(api.readZeroResultReport).toHaveBeenLastCalledWith({
      from: "2026-11-01",
      to: "2026-11-30",
    });
    expect(
      screen.getByText("No search came up empty from 2026-12-01 to 2026-12-07 (Indian days)."),
    ).toBeVisible();
  });

  it("waits for the session, and asks a guest to sign in with a staff account", async () => {
    auth.session = { status: "unknown", user: null };
    const { rerender } = await renderPage();
    expect(screen.getByText("Loading…")).toBeVisible();

    auth.session = { status: "guest", user: null };
    rerender(<ZeroResultsPage />);

    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fadmin%2Fzero-results",
    );
    expect(api.readZeroResultReport).not.toHaveBeenCalled();
  });

  it("asks to sign in again when the API says the session ended", async () => {
    answer({ status: "signed-out" });

    await renderPage();

    expect(screen.getByRole("link", { name: "Sign in" })).toBeVisible();
  });

  it.each([
    ["forbidden", "Only moderators and platform admins can see this report."],
    [
      "consent-required",
      "Your account must accept the current terms first. Sign in again to accept them.",
    ],
    [
      "invalid",
      "Check the dates: the start can't be after the end, and the range is at most 90 days.",
    ],
    ["unavailable", "We couldn't load the report. Try again."],
  ] as const)("explains %s", async (status, message) => {
    answer({ status });

    await renderPage();

    expect(screen.getByText((_, element) => element?.textContent === message)).toHaveClass("error");
  });

  it("keeps only the newest answer when the days change while one loads", async () => {
    let answerFirst: (outcome: ReportOutcome) => void = () => {};
    api.readZeroResultReport
      .mockReturnValueOnce(new Promise((resolve) => (answerFirst = resolve)))
      .mockResolvedValueOnce({ status: "unavailable" });
    await renderPage();

    fireEvent.click(screen.getByRole("button", { name: "Show" }));
    await act(async () => {});
    answerFirst({ status: "found", report });
    await act(async () => {});

    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.getByText("We couldn't load the report. Try again.")).toBeVisible();
  });
});
