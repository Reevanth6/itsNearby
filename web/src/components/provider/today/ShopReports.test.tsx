import { act, fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import OverviewPage from "@/app/(console)/provider/b/[businessId]/page";
import type { Session } from "@/lib/auth";
import type { BranchOutcome } from "@/lib/branches-api";
import type { ShopAnswer, ShopReport } from "@/lib/shop-reports-api";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aShopReport } from "./shop-report-fixtures";

// SCR-WP-16, the part R0 needs (ST-071 design §6, DEC-093): what customers say is wrong, first in
// "Needs your attention", with the way to change it and two answers.

const auth = vi.hoisted(() => ({ session: null as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1" }));
const provider = vi.hoisted(() => ({ readBusinessBranches: vi.fn() }));
vi.mock("@/lib/provider-api", () => ({ ...provider, saveLanguage: () => Promise.resolve(true) }));
vi.mock("@/lib/claims-api", () => ({
  listClaims: () => Promise.resolve({ status: "found", value: [] }),
}));
vi.mock("./TodayBranch", () => ({
  TodayBranch: (props: { children: ReactNode }) => <div>{props.children}</div>,
}));
vi.mock("./RentalChecks", () => ({
  useRentalChecks: () => undefined,
  RentalCheckRows: () => null,
  RentalChecksSaid: () => null,
}));

const api = vi.hoisted(() => ({
  readShopReports: vi.fn<(businessId: string) => Promise<BranchOutcome<ShopReport[]>>>(),
  answerShopReport:
    vi.fn<(report: ShopReport, answer: ShopAnswer) => Promise<BranchOutcome<null>>>(),
}));
vi.mock("@/lib/shop-reports-api", () => api);

const signedIn: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};
const found = (...reports: ShopReport[]) => ({ status: "found" as const, value: reports });

async function renderOverview(businessId = "business-1") {
  const overview = (id: string) => (
    <ProviderLocaleProvider>
      <BusinessContext.Provider
        value={{
          business: aBusiness({ id }),
          replace: vi.fn(),
          reload: vi.fn(),
          refresh: vi.fn(),
        }}
      >
        <OverviewPage />
      </BusinessContext.Provider>
    </ProviderLocaleProvider>
  );
  const page = await act(async () => render(overview(businessId)));
  return { move: (id: string) => act(async () => page.rerender(overview(id))) };
}
const heading = (count: number) =>
  screen.getByRole("heading", { name: `Needs your attention (${count})` });
const row = (words: string | RegExp) => within(screen.getByText(words).closest("li")!);
const PHONE = "Customers say the phone number is wrong";
const tap = (words: string | RegExp, button: string) =>
  act(async () => fireEvent.click(row(words).getByRole("button", { name: button })));

beforeEach(() => {
  auth.session = signedIn;
  provider.readBusinessBranches
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aBranch({ id: "branch-1" })] });
  api.readShopReports.mockReset().mockResolvedValue(found(aShopReport()));
  api.answerShopReport.mockReset().mockResolvedValue({ status: "found", value: null });
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-26T06:30:00Z"));
  return () => vi.useRealTimers();
});

describe("what customers say is wrong", () => {
  it("says what, how many, where, since when, and by when to answer", async () => {
    await renderOverview();
    expect(heading(1)).toBeVisible();
    const phone = row(PHONE);
    expect(phone.getByText(`${aBranch().name} · 2 people · 25 Dec`)).toBeVisible();
    expect(phone.getByText("Customers see:")).toHaveTextContent("Customers see: +91 98450 12340");
    expect(
      phone.getByText("Please answer by 28 Dec. After that our team looks at it."),
    ).toBeVisible();
    expect(phone.getByRole("link")).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1#branch-contacts",
    );
    // Each control says which report it is about.
    for (const control of [phone.getByRole("link"), ...phone.getAllByRole("button")])
      expect(control).toHaveAccessibleDescription(new RegExp(PHONE));
  });

  it.each<[Partial<ShopReport>, string, string, string]>([
    [
      { reason: "WRONG_LOCATION", people: 1 },
      "A customer says the address is wrong",
      "/provider/b/business-1/branches/branch-1#branch-location",
      "It is right",
    ],
    [
      { reason: "WRONG_COVERAGE" },
      "Customers say the area is wrong",
      "/provider/b/business-1/branches/branch-1#branch-area",
      "It is right",
    ],
    [
      { reason: "WRONG_HOURS" },
      "Customers say the opening hours are wrong",
      "/provider/b/business-1/branches/branch-1/hours",
      "It is right",
    ],
    [
      { reason: "PERMANENTLY_CLOSED" },
      "Customers say this branch has closed for good",
      "/provider/b/business-1/profile#operational-status",
      "We are open",
    ],
    [
      { reason: "WRONG_PRICE", offer: { id: "offer-1", title: "Ceiling fan" } },
      "Customers say the price is wrong",
      "/provider/b/business-1/branches/branch-1/catalog/offer-1",
      "It is right",
    ],
    [
      { reason: "WRONG_STOCK", offer: { id: "offer-1", title: "Ceiling fan" } },
      "Customers say you don't offer this",
      "/provider/b/business-1/branches/branch-1/catalog/offer-1",
      "We offer it",
    ],
  ])("leads to where each is changed: %j", async (report, words, href, right) => {
    api.readShopReports.mockResolvedValue(found(aShopReport({ currentPhone: null, ...report })));
    await renderOverview();
    expect(row(words).getByRole("link")).toHaveAttribute("href", href);
    expect(row(words).getByRole("button", { name: right })).toBeVisible();
    expect(row(words).queryByText(/Customers see/)).toBeNull();
    if (report.offer) expect(row(words).getByText(/^Ceiling fan, /)).toBeVisible();
  });

  it("says Today by the date in India, and counts one person as one", async () => {
    // 27 December has begun in India, and not yet in UTC.
    vi.setSystemTime(new Date("2026-12-26T19:00:00Z"));
    api.readShopReports.mockResolvedValue(
      found(aShopReport({ people: 1, lastReportedOn: "2026-12-27" })),
    );
    await renderOverview();
    const one = row("A customer says the phone number is wrong");
    expect(one.getByText(`${aBranch().name} · 1 person · Today`)).toBeVisible();
  });

  it("says when our team has it too, and names no branch it doesn't know", async () => {
    api.readShopReports.mockResolvedValue(
      found(aShopReport({ answerBy: "2026-12-26T06:29:00Z", branchId: "another" })),
    );
    await renderOverview();
    expect(row(PHONE).getByText("Our team is looking at it. You can still answer.")).toBeVisible();
    expect(row(PHONE).getByText(/^\s*· 2 people · 25 Dec$/)).toBeVisible();
  });

  it.each([
    ["I have fixed it", "FIXED"],
    ["It is right", "RIGHT"],
  ])("takes the answer “%s”, and the row goes", async (button, answer) => {
    api.readShopReports.mockResolvedValueOnce(found(aShopReport()));
    api.readShopReports.mockResolvedValue(found());
    await renderOverview();
    await tap(PHONE, button);
    expect(api.answerShopReport.mock.calls[0]?.slice(0, 2)).toEqual([aShopReport(), answer]);
    expect(screen.getByText("Your answer is sent.")).toHaveAttribute("role", "status");
    expect(heading(0)).toHaveFocus();
    expect(screen.queryByText(PHONE)).toBeNull();
  });

  it("keeps the row when the answer didn't get through", async () => {
    api.answerShopReport.mockResolvedValue({ status: "offline" });
    await renderOverview();
    await tap(PHONE, "It is right");
    expect(screen.getByText("Your answer wasn't sent. Try again.")).toBeVisible();
    expect(row(PHONE).getByRole("button", { name: "It is right" })).toBeEnabled();
    expect(api.readShopReports).toHaveBeenCalledOnce();
  });

  it("reads again when someone else settled it", async () => {
    api.answerShopReport.mockResolvedValue({ status: "refused", code: "invalid_state_transition" });
    await renderOverview();
    await tap(PHONE, "It is right");
    expect(screen.getByText("This report is settled already.")).toBeVisible();
    expect(api.readShopReports).toHaveBeenCalledTimes(2);
  });

  it("sends one answer at a time", async () => {
    let finish: (outcome: BranchOutcome<null>) => void = () => undefined;
    api.answerShopReport.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    await renderOverview();
    await tap(PHONE, "It is right");
    for (const button of row(PHONE).getAllByRole("button")) expect(button).toBeDisabled();
    await act(async () => finish({ status: "found", value: null }));
  });

  it("says nothing of them when they can't be read", async () => {
    api.readShopReports.mockResolvedValue({ status: "unavailable" });
    await renderOverview();
    expect(heading(0)).toBeVisible();
  });

  it("are never another business's: not before the new ones come, nor when late", async () => {
    let answerFirst: (outcome: BranchOutcome<ShopReport[]>) => void = () => undefined;
    api.readShopReports.mockImplementation((id) =>
      id === "business-1"
        ? new Promise((resolve) => (answerFirst = resolve))
        : Promise.resolve(found(aShopReport({ reason: "WRONG_HOURS" }))),
    );
    const page = await renderOverview();
    await page.move("business-2");
    await act(async () => answerFirst(found(aShopReport())));
    expect(screen.queryByText(PHONE)).toBeNull();
    expect(screen.getByText("Customers say the opening hours are wrong")).toBeVisible();

    api.readShopReports.mockImplementation((id) =>
      id === "business-1" ? Promise.resolve(found(aShopReport())) : new Promise(() => undefined),
    );
    await page.move("business-1");
    expect(screen.getByText(PHONE)).toBeVisible();
    await page.move("business-3");
    expect(screen.queryByText(PHONE)).toBeNull();
  });
});
