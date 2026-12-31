import { act, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import OverviewPage from "@/app/(console)/provider/b/[businessId]/page";
import type { Session } from "@/lib/auth";
import type { ClaimsOutcome, ClaimSummary } from "@/lib/claims-api";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aClaimSummary } from "./claim-fixtures";
import { aBranch, aBusiness } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// The overview's verification: where it stands and the way on (BUG-024, BUG-026, BUG-033).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
// What customers say is wrong has its own tests (ST-071, ShopReports.test.tsx).
vi.mock("@/lib/shop-reports-api", () => ({
  readShopReports: () => Promise.resolve({ status: "found", value: [] }),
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

describe("the verification of a new owner's business", () => {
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
  ])("BUG-026: with an open claim that is %s, says %s", async (status, says) => {
    claims(aClaimSummary({ status }));
    await renderOverview(draft());
    expect(verification()).toHaveTextContent(says);
    expect(verification()).not.toHaveTextContent("Not submitted for verification yet.");
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
  });

  it("BUG-033: a rejected claim says so, and leads to its appeal while it can", async () => {
    claims(aClaimSummary({ id: "no", status: "REJECTED", appealable: true }));
    const { unmount } = await renderOverview(draft());
    expect(verification()).toHaveTextContent("Not approved");
    expect(
      screen.getByRole("link", { name: "Your claim wasn't approved. See why, and how to appeal" }),
    ).toHaveAttribute("href", "/provider/claims/no");
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
    expect(screen.getByRole("heading", { name: "Needs your attention (1)" })).toBeVisible();
    unmount();
    claims(aClaimSummary({ status: "REJECTED", appealable: false }));
    await renderOverview(draft());
    expect(verification()).toHaveTextContent("Not approved");
    expect(screen.getByRole("link", { name: /Verify your business/ })).toBeVisible();
    expect(screen.queryByRole("link", { name: /how to appeal/ })).toBeNull();
  });

  it.each([
    ["EXPIRED", "Closed – we didn't hear from you in time"],
    ["WITHDRAWN", "Not submitted for verification yet."],
    ["LATER_STATE", "Not submitted for verification yet."],
  ])("after a claim that is %s, says %s and offers to start", async (status, says) => {
    claims(aClaimSummary({ status }));
    await renderOverview(draft());
    expect(verification()).toHaveTextContent(says);
    expect(screen.getByRole("link", { name: /Verify your business/ })).toBeVisible();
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

  // BUG-045: nothing else tells the owner that our team wrote something with its decision.
  it.each([
    ["an approval with a message", "VERIFIED", "APPROVED", true, "Message from our team"],
    ["an approval without one", "VERIFIED", "APPROVED", false, "See your claim"],
    ["an upheld appeal with a message", "UNVERIFIED", "IN_REVIEW", true, "Message from our team"],
  ])(
    "after %s, the claim's link says so",
    async (_, verificationStatus, status, hasMessage, name) => {
      claims(aClaimSummary({ id: "c-1", status, hasMessage }));
      await renderOverview(aBusiness({ verificationStatus }));
      const links = within(verification()).getAllByRole("link");
      expect(links.map((link) => [link.textContent, link.getAttribute("href")])).toEqual([
        [name, "/provider/claims/c-1"],
      ]);
    },
  );

  it("offers verification only to the person who made the draft", async () => {
    await renderOverview(draft({ roles: ["BRANCH_MANAGER"] }));
    expect(screen.queryByRole("link", { name: /Verify your business/ })).toBeNull();
  });
});
