import { act, fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import OverviewPage from "@/app/(console)/provider/b/[businessId]/page";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { ClaimsOutcome, ClaimSummary } from "@/lib/claims-api";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aClaimSummary } from "./claim-fixtures";
import { aBranch, aBusiness } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// ST-053 slice b (SCR-WP-01; design §12, §17.3, §20 U3/U4; AC-b3, AC-b4): the overview.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1" }));

type ReadBranches = (id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>;
const api = vi.hoisted(() => ({
  readBusinessBranches: vi.fn<ReadBranches>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => api);

const claimsApi = vi.hoisted(() => ({
  listClaims: vi.fn<() => Promise<ClaimsOutcome<ClaimSummary[]>>>(),
}));
vi.mock("@/lib/claims-api", () => claimsApi);

const readOffers = vi.hoisted(() => vi.fn());
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  readOffers,
}));

vi.mock("./today/TodayBranch", () => ({
  TodayBranch: (props: { summary: BranchSummary; children: ReactNode }) => (
    <div data-testid="today" data-branch={props.summary.id}>
      {props.children}
    </div>
  ),
}));

function signedIn(preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

const overview = (business: ProviderBusiness) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <OverviewPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderOverview(business = aBusiness()) {
  return act(async () => render(overview(business)));
}

beforeEach(() => {
  auth.session = signedIn();
  api.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  claimsApi.listClaims.mockReset().mockResolvedValue({ status: "found", value: [] });
  // No rental to check (ST-111; Overview.rental.test.tsx).
  readOffers
    .mockReset()
    .mockResolvedValue({ status: "found", value: { items: [], nextCursor: null } });
});

describe("Overview", () => {
  it("shows the verification line, no attention rows, and the free-tier card always", async () => {
    await renderOverview();
    expect(screen.getByRole("heading", { level: 1, name: "Overview" })).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Verification" })).toHaveTextContent(
      "Verified – we've confirmed you run this business.",
    );
    expect(screen.getByRole("heading", { name: "Needs your attention (0)" })).toBeInTheDocument();
    expect(screen.getByText("Nothing needs your attention.")).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Your listing is free forever" })).toBeVisible();
    expect(screen.queryByRole("note")).toBeNull();
    expect(api.readBusinessBranches).toHaveBeenCalledWith("business-1", "en");
    expect(document.title).toBe(`Overview – Meera Tailors – ${BRAND_NAME}`);
    expect(screen.queryByRole("link", { name: "Contact support" })).toBeNull();
  });

  it("U8: a withdrawn verification leads to support", async () => {
    await renderOverview(aBusiness({ verificationStatus: "REVOKED" }));
    expect(screen.getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
  });

  it("U15: lists a status that ended within a day after the counted rows, uncounted", async () => {
    const hourAgo = new Date(Date.now() - 3_600_000).toISOString();
    const twoDaysAgo = new Date(Date.now() - 48 * 3_600_000).toISOString();
    api.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [
        aBranch({ liveStatus: { status: "BUSY", expiresAt: hourAgo, isCurrent: false } }),
        aBranch({
          id: "branch-2",
          name: "Indiranagar",
          liveStatus: { status: "BUSY", expiresAt: twoDaysAgo, isCurrent: false },
        }),
      ],
    });
    await renderOverview();
    expect(screen.getByRole("heading", { name: "Needs your attention (0)" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 3, name: "Recently ended" })).toBeInTheDocument();
    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Jayanagar: Not recently confirmed (last: Busy, 1 hour ago)",
    ]);
  });

  it("AC-b3: lists what needs attention across the branches", async () => {
    api.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [
        aBranch({ hasHours: false }),
        aBranch({ id: "branch-2", name: "Indiranagar", locationReview: { reason: "MOVED_FAR" } }),
      ],
    });
    await renderOverview();
    expect(screen.getByRole("heading", { name: "Needs your attention (2)" })).toBeInTheDocument();
    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Jayanagar: add opening hours",
      "Indiranagar: waiting for our team to check the location",
    ]);
  });

  it("ST-053 c2: links each attention row to its branch's page", async () => {
    api.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [
        aBranch({ hasHours: false }),
        aBranch({ id: "branch 2", name: "Indiranagar", hasHours: false }),
      ],
    });
    await renderOverview();
    expect(screen.getByRole("link", { name: "Jayanagar: add opening hours" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1",
    );
    // The id is part of a path, so it is encoded (S-57: the page checks it is this business's).
    expect(screen.getByRole("link", { name: "Indiranagar: add opening hours" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch%202",
    );
  });

  it("ST-053 e1: an editor's attention rows open the catalog (S-86)", async () => {
    api.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ hasHours: false })],
    });
    await renderOverview(aBusiness({ roles: ["CATALOG_EDITOR"], permissions: [] }));
    expect(screen.getByRole("link", { name: "Jayanagar: add opening hours" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog",
    );
  });

  it.each([
    ["REJECTED", "Not approved."],
    ["PENDING", "Being checked. This usually takes up to 3 working days."],
    ["UNKNOWN_STATE", "UNKNOWN_STATE"],
  ])("explains verification %s", async (verificationStatus, says) => {
    await renderOverview(aBusiness({ verificationStatus }));
    expect(screen.getByRole("region", { name: "Verification" })).toHaveTextContent(says);
  });

  it.each([
    ["TEMPORARILY_CLOSED", "Temporarily closed"],
    ["PERMANENTLY_CLOSED", "Marked permanently closed. Contact support to reopen."],
  ])("says first that the business is %s", async (operationalStatus, says) => {
    await renderOverview(aBusiness({ operationalStatus }));
    expect(screen.getByRole("note")).toHaveTextContent(says);
    const support = within(screen.getByRole("note")).queryByRole("link", {
      name: "Contact support",
    });
    expect(support !== null).toBe(operationalStatus !== "TEMPORARILY_CLOSED");
  });

  it.each([
    ["business", aBusiness({ operationalStatus: "SUSPENDED", publishedBranchCount: 0 }), "HIDDEN"],
    ["branch", aBusiness({ publishedBranchCount: 0 }), "SUSPENDED"],
  ])(
    "asks nothing of the owner of a suspended %s, and doesn't say a shop is missing (ST-081)",
    async (_what, business, status) => {
      api.readBusinessBranches.mockResolvedValue({
        status: "found",
        value: [aBranch({ status, hasHours: false, publishBlockers: ["branch_not_publishable"] })],
      });
      await renderOverview(business);
      expect(screen.queryByText(/no shop location/)).toBeNull();
      expect(screen.queryByText(/Jayanagar/)).toBeNull();
    },
  );

  it("says it is loading the branches, then offers a retry when they can't be read", async () => {
    let answer: (outcome: ProviderOutcome<BranchSummary[]>) => void = () => {};
    api.readBusinessBranches.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await renderOverview();
    expect(document.querySelector('[aria-busy="true"] .provider-skeleton')).not.toBeNull();
    await act(async () => answer({ status: "unavailable" }));
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load this. Try again.");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(screen.getByText("Nothing needs your attention.")).toBeInTheDocument();
  });

  it("AC-b10: a Kannada page reads the branches in Kannada, dropping the English", async () => {
    let english: (outcome: ProviderOutcome<BranchSummary[]>) => void = () => {};
    api.readBusinessBranches
      .mockReturnValueOnce(new Promise((resolve) => (english = resolve)))
      .mockResolvedValueOnce({
        status: "found",
        value: [aBranch({ nameKn: "ಜಯನಗರ", hasHours: false })],
      });
    const { rerender } = await renderOverview();
    auth.session = signedIn("kn");
    await act(async () => rerender(overview(aBusiness())));
    expect(api.readBusinessBranches).toHaveBeenLastCalledWith("business-1", "kn");
    await act(async () =>
      english({ status: "found", value: [aBranch({ hasHours: false, name: "Late" })] }),
    );
    expect(screen.getByRole("heading", { level: 1, name: "ಸಾರಾಂಶ" })).toBeInTheDocument();
    expect(screen.getByRole("listitem")).toHaveTextContent("ಜಯನಗರ: ತೆರೆಯುವ ಸಮಯ ಸೇರಿಸಿ");
  });

  it("§28.1: links the newest claim on this business, found by its target", async () => {
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [
        aClaimSummary({ id: "other", target: { businessId: "business-2", name: "Ravi" } }),
        aClaimSummary({ id: "newest" }),
        aClaimSummary({ id: "older" }),
      ],
    });
    await renderOverview();
    expect(screen.getByRole("link", { name: "See your claim" })).toHaveAttribute(
      "href",
      "/provider/claims/newest",
    );
  });

  it("leaves the claim link out when there is none or the claims can't be read", async () => {
    await renderOverview();
    expect(screen.queryByRole("link", { name: "See your claim" })).toBeNull();
    claimsApi.listClaims.mockResolvedValue({ status: "unavailable" });
    await renderOverview(aBusiness({ id: "business-2" }));
    expect(screen.queryByRole("link", { name: "See your claim" })).toBeNull();
  });

  const draft = (changes: Partial<ProviderBusiness> = {}) =>
    aBusiness({ verificationStatus: "UNVERIFIED", roles: ["DRAFT_CREATOR"], ...changes });
  const claims = (...value: ClaimSummary[]) =>
    claimsApi.listClaims.mockResolvedValue({ status: "found", value });
  const verification = () => screen.getByRole("region", { name: "Verification" });

  it("BUG-024: a new owner's only business leads on to its verification", async () => {
    // Another business's claim and a withdrawn one don't count.
    claims(
      aClaimSummary({ status: "SUBMITTED", target: { businessId: "business-2", name: "Ravi" } }),
      aClaimSummary({ status: "WITHDRAWN" }),
    );
    await renderOverview(draft());
    expect(screen.getByRole("heading", { name: "Needs your attention (1)" })).toBeVisible();
    expect(
      screen.getByRole("link", { name: "Verify your business, so that customers can find it" }),
    ).toHaveAttribute("href", "/provider/onboarding?step=relationship&business=business-1");
    expect(verification()).toHaveTextContent("Not submitted for verification yet.");
  });

  it.each([
    ["DRAFT", "Not submitted yet"],
    ["SUBMITTED", "Being checked. This usually takes up to 3 working days."],
    ["IN_REVIEW", "Being checked. This usually takes up to 3 working days."],
    ["INFO_REQUESTED", "We need more from you"],
    ["APPEALED", "Appeal sent – being reviewed again"],
  ])("BUG-026: with a claim that is %s, says %s", async (status, says) => {
    claims(aClaimSummary({ status }));
    await renderOverview(draft());
    expect(verification()).toHaveTextContent(says);
    expect(verification()).not.toHaveTextContent("Not submitted for verification yet.");
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
  });

  it("doesn't guess while the claims are unread, or can't be read", async () => {
    claimsApi.listClaims.mockReturnValue(new Promise(() => {}));
    const { unmount } = await renderOverview(draft());
    expect(verification()).not.toHaveTextContent("Not submitted");
    expect(within(verification()).queryByRole("paragraph")).toBeNull();
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
    unmount();
    claimsApi.listClaims.mockResolvedValue({ status: "unavailable" });
    await renderOverview(draft());
    expect(verification()).toHaveTextContent(/couldn't load your claims/i);
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
  });

  it("offers verification only to the person who made the draft", async () => {
    await renderOverview(draft({ roles: ["BRANCH_MANAGER"] }));
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
  });

  it("DEC-059 item 3: verified with no published branch, customers can't find it", async () => {
    await renderOverview(aBusiness({ publishedBranchCount: 0 }));
    expect(screen.getByRole("region", { name: "Verification" })).toHaveTextContent(
      "Customers can't find it yet – it has no shop location.",
    );
  });

  it("drops a late claims list after the page has gone", async () => {
    let late: (outcome: ClaimsOutcome<ClaimSummary[]>) => void = () => {};
    claimsApi.listClaims.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const { unmount } = await renderOverview();
    unmount();
    await act(async () => late({ status: "found", value: [aClaimSummary()] }));
    expect(screen.queryByRole("link", { name: "See your claim" })).toBeNull();
  });
});

describe("a branch's day on the overview (ST-097a)", () => {
  const two = [
    aBranch({ id: "branch-1", name: "Jayanagar" }),
    aBranch({ id: "branch-2", name: "Domlur" }),
  ];
  const today = () => screen.queryByTestId("today");

  it("shows the only branch's, what needs attention in it, and nothing to choose", async () => {
    await renderOverview();

    expect(today()).toHaveAttribute("data-branch", "branch-1");
    expect(within(today()!).getByText("Nothing needs your attention.")).toBeVisible();
    expect(screen.queryByRole("combobox")).toBeNull();
  });

  it("shows the first of several, and the one chosen", async () => {
    api.readBusinessBranches.mockResolvedValue({ status: "found", value: two });
    await renderOverview();
    expect(today()).toHaveAttribute("data-branch", "branch-1");

    fireEvent.change(screen.getByRole("combobox", { name: "Choose a branch" }), {
      target: { value: "branch-2" },
    });

    expect(today()).toHaveAttribute("data-branch", "branch-2");
  });

  it("leaves a suspended branch out", async () => {
    const value = [{ ...two[0], status: "SUSPENDED" }, two[1]];
    api.readBusinessBranches.mockResolvedValue({ status: "found", value });
    await renderOverview();

    expect(today()).toHaveAttribute("data-branch", "branch-2");
    expect(screen.queryByRole("combobox")).toBeNull();
  });

  it("shows none for a business without a branch, or a suspended one", async () => {
    api.readBusinessBranches.mockResolvedValue({ status: "found", value: [] });
    const { unmount } = await renderOverview();
    expect(today()).toBeNull();
    expect(screen.getByText("Nothing needs your attention.")).toBeVisible();
    unmount();

    api.readBusinessBranches.mockResolvedValue({ status: "found", value: two });
    await renderOverview(aBusiness({ operationalStatus: "SUSPENDED" }));
    expect(today()).toBeNull();
  });
});
