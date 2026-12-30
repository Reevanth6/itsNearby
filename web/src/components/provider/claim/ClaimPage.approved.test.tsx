import { act, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import ClaimStatusPage from "@/app/(console)/provider/claims/[claimId]/page";
import type { Claim, ClaimsOutcome } from "@/lib/claims-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { signedIn } from "../branch/branch-test-kit";
import { aClaim } from "../claim-fixtures";
import { aBranch } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";

// SCR-WP-03 (design §27.2; DEC-059 item 3): an approved claim, and what a business created here
// still has to do. The other statuses are in ClaimPage.test.tsx.

vi.mock("@/lib/auth", () => ({
  useSession: () => signedIn(),
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ claimId: "claim-1" }),
  usePathname: () => "/provider/claims/claim-1",
}));
const api = vi.hoisted(() => ({
  readClaim: vi.fn<(id: string) => Promise<ClaimsOutcome<Claim>>>(),
}));
vi.mock("@/lib/claims-api", () => api);
const business = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => business);

async function renderPage(claim: Claim) {
  api.readClaim.mockResolvedValue({ status: "found", value: claim });
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <ClaimStatusPage />
      </ProviderLocaleProvider>,
    ),
  );
}

beforeEach(() => {
  api.readClaim.mockReset();
  business.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [] });
});

describe("an approved claim", () => {
  it("APPROVED: verified, with a link to the business", async () => {
    await renderPage(aClaim({ status: "APPROVED" }));
    expect(screen.getByText("We've confirmed you run this business.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Go to your business" })).toHaveAttribute(
      "href",
      "/provider/b/business-1",
    );
    expect(screen.queryByText(/Customers can't find it/)).toBeNull();
    expect(business.readBusinessBranches).not.toHaveBeenCalled();
  });

  // BUG-045: staff may write something with any decision (UX-AD-03), and their form says that the
  // claimant sees it.
  it.each([
    ["an approval", aClaim({ status: "APPROVED", decisionNote: "Welcome!\nAdd your hours." })],
    [
      "an upheld appeal",
      aClaim({ status: "IN_REVIEW", decisionNote: "Welcome!\nAdd your hours." }),
    ],
  ])("shows our team's message with %s, as plain text", async (_, claim) => {
    await renderPage(claim);
    const message = screen.getByRole("region", { name: "Message from our team" });
    const text = within(message).getByText(/Welcome!/);
    expect(text.textContent).toBe("Welcome!\nAdd your hours.");
    expect(text).toHaveClass("provider-note");
    expect(text).toHaveAttribute("dir", "auto");
  });

  it.each(["APPROVED", "IN_REVIEW", "SUBMITTED", "APPEALED"])(
    "%s without a message has no place for one",
    async (status) => {
      await renderPage(aClaim({ status }));
      expect(screen.queryByRole("region", { name: "Message from our team" })).toBeNull();
    },
  );

  // DEC-059 item 3, BUG-083: a business created here isn't found until a branch is published.
  const aNewBusiness = aClaim({ status: "APPROVED", claimType: "NEW_BUSINESS_VERIFICATION" });

  it.each([
    ["it has no branch", []],
    ["its branches wait to be published", ["DRAFT", "HIDDEN"]],
  ])("a new business says what to publish while %s", async (_, statuses) => {
    business.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: statuses.map((status) => aBranch({ id: status, status })),
    });
    await renderPage(aNewBusiness);
    expect(business.readBusinessBranches).toHaveBeenCalledWith("business-1", "en");
    expect(
      screen.getByText(
        "Customers can't find it until you publish your shop's address or the areas you serve.",
      ),
    ).toBeVisible();
  });

  it.each<[string, ProviderOutcome<BranchSummary[]>]>([
    [
      "a branch is published",
      { status: "found", value: [aBranch({ status: "HIDDEN" }), aBranch({ id: "branch-2" })] },
    ],
    [
      "our team suspended its branch",
      { status: "found", value: [aBranch({ status: "SUSPENDED" })] },
    ],
    ["the branches can't be read", { status: "unavailable" }],
    ["the person no longer works there", { status: "not-found" }],
  ])("a new business says nothing of it when %s", async (_, read) => {
    business.readBusinessBranches.mockResolvedValue(read);
    await renderPage(aNewBusiness);
    expect(screen.getByRole("link", { name: "Go to your business" })).toBeVisible();
    expect(screen.queryByText(/Customers can't find it/)).toBeNull();
  });

  it("says nothing of it until the branches are read", async () => {
    business.readBusinessBranches.mockReturnValue(new Promise(() => {}));
    await renderPage(aNewBusiness);
    expect(screen.getByText("We've confirmed you run this business.")).toBeVisible();
    expect(screen.queryByText(/Customers can't find it/)).toBeNull();
  });
});
