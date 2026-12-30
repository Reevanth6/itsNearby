import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { anOfferNow, aReportCase } from "@/components/admin/reports/fixtures";
import type { Session } from "@/lib/auth";
import type { ReportCase, ReportOutcome } from "@/lib/report-admin-api";
import { fieldErrors } from "@/test/field-errors";
import ReportCasePage from "./page";

// AD-07, the part R0 needs (ST-071 design §6, DEC-093): one case, closing it, asking the shop
// again.

const auth = vi.hoisted(() => ({ session: null as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({ useParams: () => ({ caseId: "case-1" }) }));
type Answer = Promise<ReportOutcome<ReportCase>>;
type Read = { id: string; version: number };
const api = vi.hoisted(() => ({
  readReport: vi.fn<(id: string) => Answer>(),
  decideReport: vi.fn<(read: Read, decision: { outcome: string; note: string }) => Answer>(),
  askShop: vi.fn<(read: Read) => Answer>(),
}));
vi.mock("@/lib/report-admin-api", () => api);

const staff: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};
const done = (value: ReportCase) => ({ status: "done" as const, value });
const closed = aReportCase(
  {
    canAskShop: false,
    history: [
      { kind: "SHOP_ASKED", code: null, note: null, at: "2026-12-22T05:00:00Z" },
      { kind: "STAFF_CLOSED", code: "FIXED", note: "Rang them.", at: "2026-12-25T06:30:00Z" },
    ],
  },
  { outcome: "FIXED", closedAt: "2026-12-25T06:30:00Z", why: null, version: 5 },
);
const renderPage = () => act(async () => render(<ReportCasePage />));
const press = (name: string) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));

beforeEach(() => {
  auth.session = staff;
  api.readReport.mockReset().mockResolvedValue(done(aReportCase()));
  api.decideReport.mockReset().mockResolvedValue(done(closed));
  api.askShop.mockReset().mockResolvedValue(done(aReportCase()));
});

afterEach(() => {
  vi.useRealTimers();
});

describe("a report", () => {
  it("shows what customers see, what people said and what the shop answered", async () => {
    await renderPage();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Phone number: Ravi Electricals",
    );
    const page = screen.getByRole("main");
    for (const text of [
      "3 people say so. The shop says it is right",
      "The shop's answer: “It is right.” 24 Dec 2026",
      "+91 98450 12340",
      "12, 5th Block",
      "Koramangala · Open the business (to suspend it) · See its page",
      "What people said (3)",
      "“It should be 98450 12345”",
      "No words",
      "The shop answered. “It is right.”",
      "Case number: case-1",
    ])
      expect(page).toHaveTextContent(text);
    expect(screen.getByRole("link", { name: "Open the business" })).toHaveAttribute(
      "href",
      "/admin/businesses/business-1",
    );
    expect(screen.getByRole("link", { name: "See its page" })).toHaveAttribute(
      "href",
      "/en/b/0193b000-0000-7000-8000-0000000000aa",
    );
  });

  it("names an item, and says when the shop is hidden, has no phone or has time left", async () => {
    api.readReport.mockResolvedValue(
      done(
        aReportCase(
          { now: null, shopAnswer: null, shopAnsweredAt: null },
          { offer: { id: "offer-1", title: "Ceiling fan" }, why: null, isOverdue: true },
        ),
      ),
    );
    const { unmount } = await renderPage();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Phone number: Ceiling fan",
    );
    expect(screen.getByText(/isn't public now/)).toBeVisible();
    expect(screen.queryByRole("link", { name: "See its page" })).toBeNull();
    expect(screen.getByText(/With the shop until 24 Dec 2026/)).toBeVisible();
    expect(screen.getByText("Overdue")).toBeVisible();
    unmount();
    const now = { ...aReportCase().now!, phone: null, address: null, localityName: null };
    api.readReport.mockResolvedValue(done(aReportCase({ now })));
    await renderPage();
    expect(screen.getByText("None")).toBeVisible();
    expect(screen.getByText("Only its area is shown")).toBeVisible();
  });

  describe("about an item (BUG-055)", () => {
    const priceReport = (offerNow: ReportCase["offerNow"]) =>
      done(
        aReportCase(
          { offerNow },
          { reason: "WRONG_PRICE", offer: { id: "offer-1", title: "Ceiling fan" } },
        ),
      );
    /** What stands under a term of "What customers see"; null when the term isn't there. */
    const under = (term: string) =>
      screen.queryByText(term, { selector: "dt" })?.nextElementSibling?.textContent ?? null;

    it("shows its price as customers see it, and when the shop confirmed it", async () => {
      vi.useFakeTimers({ now: new Date("2026-12-24T05:00:00Z"), toFake: ["Date"] });
      api.readReport.mockResolvedValue(priceReport(anOfferNow()));

      await renderPage();

      expect(under("Price")).toBe("₹2,499 · Confirmed 4 days ago");
      expect(under("Price confirmed by the shop")).toMatch(/^20 Dec 2026, 10:30/);
      expect(under("Stock")).toBe("In stock · Confirmed 4 days ago");
      expect(screen.getByRole("link", { name: "Havells ceiling fan" })).toHaveAttribute(
        "href",
        `/en/b/${aReportCase().branchId}/o/havells-ceiling-fan-${anOfferNow().id}`,
      );
    });

    it("says that no confirmation counts, and nothing of a stock there isn't", async () => {
      const price = { ...anOfferNow().price, confirmedAt: null, freshness: "STALE" as const };
      api.readReport.mockResolvedValue(priceReport(anOfferNow({ price, stock: null })));

      await renderPage();

      expect(under("Price")).toBe("₹2,499 · Not recently confirmed");
      expect(under("Price confirmed by the shop")).toBe("Not yet");
      expect(under("Stock")).toBeNull();
    });

    it.each([
      ["MEN" as const, "₹9,500 for one person · Confirmed"],
      [null, "₹9,500 · Confirmed"],
    ])(
      "says whose rent it is only where the item's own page does (guests: %s)",
      async (guests, shown) => {
        const price = { ...anOfferNow().price, amountInr: 9500 };
        const room = anOfferNow({ price, stock: null, stay: { guests, included: [] } });
        api.readReport.mockResolvedValue(priceReport(room));

        await renderPage();

        expect(under("Price")).toContain(shown);
      },
    );

    it("says nothing of a stock the shop doesn't know", async () => {
      const stock = { status: "UNKNOWN" as const, confirmedAt: null, freshness: "STALE" as const };
      api.readReport.mockResolvedValue(priceReport(anOfferNow({ stock })));

      await renderPage();

      expect(under("Stock")).toBeNull();
    });

    it("says when customers can't see the item now, and names none for a shop", async () => {
      api.readReport.mockResolvedValue(priceReport(null));
      const { unmount } = await renderPage();
      expect(under("Item")).toBe("Customers can't see this item now.");
      expect(under("Price")).toBeNull();
      unmount();

      api.readReport.mockResolvedValue(done(aReportCase()));
      await renderPage();
      expect(under("Item")).toBeNull();
    });
  });

  it("is closed with an outcome and a note, and then says so", async () => {
    await renderPage();
    await press("Close the report");
    expect(api.decideReport).not.toHaveBeenCalled();
    for (const finding of screen.getAllByRole("radio"))
      expect(finding).toHaveAccessibleDescription("Choose what you found.");
    fireEvent.click(screen.getByLabelText("The shop fixed it"));
    expect(fieldErrors()).toEqual([]);
    fireEvent.change(screen.getByLabelText(/Note for staff/), { target: { value: "Rang them." } });
    api.readReport.mockResolvedValue(done(closed));

    await press("Close the report");

    expect(api.decideReport.mock.calls[0]).toEqual([
      aReportCase().summary,
      { outcome: "FIXED", note: "Rang them." },
    ]);
    expect(screen.getByText("The report is closed.")).toHaveFocus();
    expect(screen.getByText(/^Closed 25 Dec 2026.*: The shop fixed it$/)).toBeVisible();
    expect(screen.getByText(/We closed it. The shop fixed it/)).toHaveTextContent("“Rang them.”");
    expect(screen.queryByRole("button", { name: "Close the report" })).toBeNull();
  });

  it("goes back to the shop only when it can be asked", async () => {
    const { unmount } = await renderPage();
    await press("Ask the shop again");
    expect(api.askShop).toHaveBeenCalledWith(aReportCase().summary);
    expect(screen.getByText("The shop is asked again. It has 3 days.")).toHaveFocus();
    unmount();
    api.readReport.mockResolvedValue(done(aReportCase({ canAskShop: false })));
    await renderPage();
    expect(screen.queryByRole("button", { name: "Ask the shop again" })).toBeNull();
  });

  it("sends one action at a time, says why one was refused, and reads again", async () => {
    let finish: (outcome: ReportOutcome<ReportCase>) => void = () => undefined;
    api.askShop.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    await renderPage();
    await press("Ask the shop again");
    expect(screen.getByRole("button", { name: "Saving…" })).toBeDisabled();
    await act(async () => finish({ status: "refused", refusal: "changed" }));
    expect(screen.getByRole("alert")).toHaveTextContent(/changed since you opened it/);
    await press("Reload");
    expect(api.readReport).toHaveBeenCalledTimes(2);
  });

  it("isn't shown to someone with a part in the business", async () => {
    api.readReport.mockResolvedValue({ status: "refused", refusal: "conflict-of-interest" });
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent(/Another staff member must handle it/);
    expect(screen.queryByText(/What people said/)).toBeNull();
  });

  it("loads first", async () => {
    api.readReport.mockReturnValue(new Promise(() => undefined));
    await renderPage();
    expect(screen.getByText("Loading the report…")).toBeVisible();
  });
});
