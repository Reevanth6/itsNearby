import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import ProviderHomePage from "@/app/(console)/provider/page";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { ClaimsOutcome, ClaimSummary } from "@/lib/claims-api";
import type { MyBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aClaimSummary } from "./claim-fixtures";
import { aMyBusiness } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";

// ST-053 slice b (`/provider`; design §17.3; AC-b1, AC-b2): where a provider starts.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const router = vi.hoisted(() => ({ replace: vi.fn<(path: string) => void>() }));
vi.mock("next/navigation", () => ({ useRouter: () => router }));

const api = vi.hoisted(() => ({
  readMyBusinesses: vi.fn<() => Promise<ProviderOutcome<MyBusiness[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => api);

const claimsApi = vi.hoisted(() => ({
  listClaims: vi.fn<() => Promise<ClaimsOutcome<ClaimSummary[]>>>(),
}));
vi.mock("@/lib/claims-api", () => claimsApi);

function signedIn(id = "user-1"): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  };
}

const home = () => (
  <ProviderLocaleProvider>
    <ProviderHomePage />
  </ProviderLocaleProvider>
);

function isLoading(): boolean {
  return document.querySelector('[aria-busy="true"] .provider-skeleton') !== null;
}

async function renderHome() {
  return act(async () => render(home()));
}

beforeEach(() => {
  auth.session = signedIn();
  router.replace.mockReset();
  api.readMyBusinesses.mockReset().mockResolvedValue({ status: "found", value: [] });
  claimsApi.listClaims.mockReset().mockResolvedValue({ status: "found", value: [] });
});

describe("ProviderHome", () => {
  it("asks a guest to sign in and come back to the dashboard", async () => {
    auth.session = { status: "guest", user: null };
    await renderHome();
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fprovider",
    );
    expect(api.readMyBusinesses).not.toHaveBeenCalled();
  });

  it("U17: shows the skeleton while loading, then says it is slow and reads again", async () => {
    vi.useFakeTimers();
    api.readMyBusinesses.mockReturnValue(new Promise(() => {}));
    await renderHome();
    expect(isLoading()).toBe(true);
    expect(screen.getByRole("main")).not.toHaveTextContent("Still loading");
    await act(async () => vi.advanceTimersByTime(8_000));
    expect(screen.getByRole("main")).toHaveTextContent("Still loading… slow connection");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(api.readMyBusinesses).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("main")).not.toHaveTextContent("Still loading");
    vi.useRealTimers();
  });

  it("U18: has a language switch for a guest, which changes this tab only", async () => {
    auth.session = { status: "guest", user: null };
    await renderHome();
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "ಕನ್ನಡ" })));
    const signIn = "ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ನಿರ್ವಹಿಸಲು ಸೈನ್ ಇನ್ ಮಾಡಿ";
    expect(screen.getByRole("link", { name: signIn })).toBeVisible();
    expect(api.saveLanguage).not.toHaveBeenCalled();
  });

  it("AC-b1: with no business, shows the way to create or claim one", async () => {
    await renderHome();
    expect(
      screen.getByRole("heading", { level: 1, name: "Create or claim your business" }),
    ).toBeInTheDocument();
    expect(router.replace).not.toHaveBeenCalled();
    expect(document.title).toBe(`Create or claim your business – ${BRAND_NAME}`);
    // BUG-051: "For businesses" led them here, so the page that explains it is one press on.
    expect(screen.getByRole("link", { name: "What a free listing gives you" })).toHaveAttribute(
      "href",
      "/en/for-business",
    );
  });

  it("BUG-051: the page that explains a listing opens in the owner's language", async () => {
    auth.session = { ...signedIn(), user: { ...signedIn().user!, preferredLocale: "kn" } };
    await renderHome();
    const link = screen.getByRole("link", { name: "ಉಚಿತ ಪಟ್ಟಿಯಿಂದ ನಿಮಗೆ ಏನು ಸಿಗುತ್ತದೆ" });
    expect(link).toHaveAttribute("href", "/kn/for-business");
  });

  it("AC-b2: with one business, goes straight to it by its URL", async () => {
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness({ id: "a/b" })],
    });
    await renderHome();
    expect(router.replace).toHaveBeenCalledWith("/provider/b/a%2Fb");
    expect(isLoading()).toBe(true);
  });

  it("AC-b2: with several, lists them to choose from", async () => {
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness(), aMyBusiness({ id: "business-2", name: "Ravi Stores" })],
    });
    await renderHome();
    expect(screen.getByRole("heading", { level: 1, name: "Choose a business" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Ravi Stores" })).toHaveAttribute(
      "href",
      "/provider/b/business-2",
    );
    expect(document.title).toBe(`Choose a business – ${BRAND_NAME}`);
  });

  it("U23: names a business in Kannada on a Kannada page when it has a Kannada name", async () => {
    auth.session = { ...signedIn(), user: { ...signedIn().user!, preferredLocale: "kn" } };
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness({ nameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }), aMyBusiness({ id: "b-2", name: "Ravi" })],
    });
    await renderHome();
    expect(screen.getByRole("link", { name: "ಮೀರಾ ಟೈಲರ್ಸ್" })).toHaveAttribute("lang", "kn");
    expect(screen.getByRole("link", { name: "Ravi" })).not.toHaveAttribute("lang");
  });

  it("offers a retry when the list couldn't be read", async () => {
    api.readMyBusinesses.mockResolvedValueOnce({ status: "unavailable" });
    await renderHome();
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load this. Try again.");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(screen.getByRole("heading", { name: "Create or claim your business" })).toBeVisible();
  });

  it("drops the last person's late list after a sign-out", async () => {
    let late: (outcome: ProviderOutcome<MyBusiness[]>) => void = () => {};
    api.readMyBusinesses.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const { rerender } = await renderHome();
    auth.session = { status: "guest", user: null };
    await act(async () => rerender(home()));
    await act(async () => late({ status: "found", value: [aMyBusiness()] }));
    expect(router.replace).not.toHaveBeenCalled();
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  });

  it("§30 item 5: one business and an open claim stays home and lists it", async () => {
    api.readMyBusinesses.mockResolvedValue({ status: "found", value: [aMyBusiness()] });
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [aClaimSummary({ status: "SUBMITTED" })],
    });
    await renderHome();
    expect(router.replace).not.toHaveBeenCalled();
    expect(
      screen.getByRole("link", { name: "Lakshmi Stores: Submitted – waiting for review" }),
    ).toHaveAttribute("href", "/provider/claims/claim-1");
  });

  it("BUG-033: one business and a claim that can be appealed stays home and lists it", async () => {
    api.readMyBusinesses.mockResolvedValue({ status: "found", value: [aMyBusiness()] });
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [aClaimSummary({ status: "REJECTED", appealable: true })],
    });
    await renderHome();
    expect(router.replace).not.toHaveBeenCalled();
    expect(screen.getByRole("link", { name: "Lakshmi Stores: Not approved" })).toHaveAttribute(
      "href",
      "/provider/claims/claim-1",
    );
  });

  it("§30.1 item 8: one business and unread claims stays home and says so", async () => {
    api.readMyBusinesses.mockResolvedValue({ status: "found", value: [aMyBusiness()] });
    claimsApi.listClaims.mockResolvedValueOnce({ status: "unavailable" });
    await renderHome();
    expect(router.replace).not.toHaveBeenCalled();
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load your claims.");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(router.replace).toHaveBeenCalledWith("/provider/b/business-1");
  });

  it("U45, U61: lists INFO_REQUESTED, other open claims, then those still appealable", async () => {
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [
        aClaimSummary({
          id: "rejected",
          status: "REJECTED",
          appealable: true,
          target: { businessId: "r", name: "R" },
        }),
        aClaimSummary({
          id: "past-appeal",
          status: "REJECTED",
          target: { businessId: "p", name: "P" },
        }),
        aClaimSummary({ id: "old", status: "IN_REVIEW", target: { businessId: "o", name: "Old" } }),
        aClaimSummary({ id: "done", status: "APPROVED", target: { businessId: "d", name: "D" } }),
        aClaimSummary({
          id: "new",
          status: "SUBMITTED",
          createdAt: "2026-12-19T05:00:00Z",
          target: { businessId: "n", name: "New" },
        }),
        aClaimSummary({
          id: "ask",
          status: "INFO_REQUESTED",
          target: { businessId: "a", name: "A" },
        }),
      ],
    });
    await renderHome();
    const section = screen.getByRole("region", { name: "Your claims" });
    const links = Array.from(section.querySelectorAll("a")).map((link) =>
      link.getAttribute("href"),
    );
    expect(links).toEqual(["ask", "new", "old", "rejected"].map((id) => `/provider/claims/${id}`));
  });

  it("U57: a claim's business name is isolated, and marked Kannada when it is", async () => {
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [aClaimSummary({ target: { businessId: "k", name: "ಮೀರಾ ಟೈಲರ್ಸ್" } })],
    });
    await renderHome();
    const name = screen.getByRole("region", { name: "Your claims" }).querySelector("bdi");
    expect(name).toHaveTextContent("ಮೀರಾ ಟೈಲರ್ಸ್");
    expect(name).toHaveAttribute("lang", "kn");
  });

  it("lists no claims section when the person has none to show", async () => {
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [aClaimSummary({ status: "WITHDRAWN" })],
    });
    await renderHome();
    expect(screen.queryByRole("region", { name: "Your claims" })).toBeNull();
    expect(screen.getByRole("link", { name: "Create or claim your business" })).toHaveAttribute(
      "href",
      "/provider/onboarding",
    );
  });

  it("§28.1: Start verification only for the person's draft with no open claim", async () => {
    const draft = { roles: ["DRAFT_CREATOR"], verificationStatus: "UNVERIFIED" };
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [
        aMyBusiness({ ...draft, id: "free", name: "Free" }),
        aMyBusiness({ ...draft, id: "claimed", name: "Claimed" }),
        aMyBusiness({ id: "owned", name: "Owned" }),
        aMyBusiness({ roles: ["DRAFT_CREATOR"], id: "done", name: "Done" }),
      ],
    });
    claimsApi.listClaims.mockResolvedValue({
      status: "found",
      value: [
        aClaimSummary({ status: "IN_REVIEW", target: { businessId: "claimed", name: "Claimed" } }),
        aClaimSummary({
          id: "c-2",
          status: "REJECTED",
          target: { businessId: "free", name: "Free" },
        }),
      ],
    });
    await renderHome();
    const starts = screen.getAllByRole("link", { name: /^Start verification for/ });
    expect(starts).toHaveLength(1);
    expect(starts[0]).toHaveAccessibleName("Start verification for Free");
    expect(starts[0]).toHaveAttribute(
      "href",
      "/provider/onboarding?step=relationship&business=free",
    );
    expect(screen.getByRole("link", { name: "Create or claim another business" })).toBeVisible();
  });

  it("offers no Start verification when the claims couldn't be read", async () => {
    const draft = { roles: ["DRAFT_CREATOR"], verificationStatus: "UNVERIFIED" };
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness({ ...draft }), aMyBusiness({ id: "b-2", name: "Ravi" })],
    });
    claimsApi.listClaims.mockResolvedValue({ status: "offline" });
    await renderHome();
    expect(screen.queryByRole("link", { name: /^Start verification for/ })).toBeNull();
  });
});
