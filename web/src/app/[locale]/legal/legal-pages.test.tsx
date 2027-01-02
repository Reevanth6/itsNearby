import { cleanup, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { LegalPolicies } from "@/lib/legal";
import { RANKING_FACTORS } from "@/lib/ranking-factors";
import { expectNotFound } from "@/test/expect-not-found";
import { GUEST, startAs } from "@/test/session-store";
import AboutPage from "./about/page";
import GrievanceOfficerPage from "./grievance-officer/page";
import RankingPage from "./how-results-are-ordered/page";
import PrivacyPage from "./privacy/page";
import TermsPage from "./terms/page";
import VerifiedBusinessPage from "./verified-business/page";

// ST-080 slice 3 (design §2, LEG-01, LEG-04): the legal pages, English only, from the policies API.
const getLegalPolicies = vi.hoisted(() => vi.fn<() => Promise<Lookup<LegalPolicies>>>());
vi.mock("@/lib/legal", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/legal")>()),
  getLegalPolicies,
}));
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

const legal: LegalPolicies = {
  policies: [
    { type: "TERMS", version: "2026-12-01", effectiveDate: "2026-12-01" },
    { type: "PRIVACY", version: "2026-12-05", effectiveDate: null },
  ],
  grievanceOfficer: {
    name: "Grievance Officer (to be named)",
    email: "grievance@example.invalid",
    postalAddress: "2 Test Road, Bengaluru 560001",
  },
  operator: {
    legalName: "Example Services Private Limited",
    registeredOffice: "1 Test Road, Bengaluru 560001",
    companyNumber: "U00000KA2027PTC000000",
    customerCareEmail: "care@example.invalid",
    customerCarePhone: "080 0000 0000",
  },
  grievancePeriods: { acknowledgeWithinHours: 24, resolveWithinDays: 7 },
};

const props = (locale: string) => ({ params: Promise.resolve({ locale }) });

async function expectRedirect(rendering: Promise<unknown>, location: string) {
  // Next signals permanentRedirect with an error whose digest holds the location and 308.
  await expect(rendering).rejects.toMatchObject({
    digest: expect.stringMatching(new RegExp(`;${location};308;`)),
  });
}

beforeEach(() => {
  getLegalPolicies.mockResolvedValue({ status: "found", value: legal });
});

describe("legal pages (ST-080, LEG-04)", () => {
  it("shows the Terms' version and effective date from the API, marked as a draft", async () => {
    render(await TermsPage(props("en")));

    expect(screen.getByRole("heading", { level: 1, name: "Terms of Use" })).toBeInTheDocument();
    expect(screen.getByRole("note")).toHaveTextContent("Draft: legal review pending.");
    expect(
      screen.getByText("Version 2026-12-01, in effect from 1 December 2026"),
    ).toBeInTheDocument();
    expect(screen.getByText(/grievance@example\.invalid/)).toBeInTheDocument();
  });

  it("says that closing the account withdraws consent, and where (BUG-105, DEC-134)", async () => {
    render(await PrivacyPage(props("en")));

    const link = screen.getByRole("link", { name: "Your data" });
    expect(link).toHaveAttribute("href", "/en/account");
    expect(link.closest("li")).toHaveTextContent(
      "withdraw your consent: close your account under Your data. That page says first what is " +
        "deleted and what stays;",
    );
  });

  it("says when the Privacy Notice's version is not yet in effect", async () => {
    render(await PrivacyPage(props("en")));

    expect(screen.getByText("Version 2026-12-05, not yet in effect")).toBeInTheDocument();
    // Security ST-094 S-1: sign-in codes go through WhatsApp, so India alone can't be promised.
    expect(screen.getByText(/We keep your account and our records in India\./)).toHaveTextContent(
      "to our messaging provider and to WhatsApp (Meta), which may process them outside India.",
    );
    expect(screen.queryByText("Your data is stored in India.")).toBeNull();
    // DEC-099: a claim's messages and our notes go with its evidence; one never submitted, sooner.
    expect(
      screen.getByText(/^A claim's evidence and messages, and our notes on it:/),
    ).toHaveTextContent(
      "1 year after the claim is rejected, withdrawn or closed without a reply, 3 years after it " +
        "is approved or the verification is withdrawn, also when you close your account. If you " +
        "withdraw a claim before you submit it, or don't submit it within 90 days, both are " +
        "deleted. That a claim was made, its dates and its result stay.",
    );
    // DEC-102: a number the shop took down goes too.
    expect(
      screen.getByText(/^A shop's earlier phone numbers, after it changes them:/),
    ).toHaveTextContent(
      "90 days, to undo a change that the owner didn't make. Longer only while our staff check it.",
    );
  });

  it("BUG-104: the notice names the record of a tap on Call, and how long it is kept", async () => {
    render(await PrivacyPage(props("en")));

    expect(
      screen.getByText("Your taps on Call, Directions and WhatsApp").parentElement,
    ).toHaveTextContent(
      "Your taps on Call, Directions and WhatsApp: the time, the button, the business and, from a " +
        "list of results, its place there. We use them to count the contacts a business gets and " +
        "to find false taps. We keep them with a random number that changes, not with your " +
        "account or mobile number, and the business never learns who tapped.",
    );
    expect(
      screen.getByText("Your taps on Call, Directions and WhatsApp: about 4 months at the most."),
    ).toBeInTheDocument();
  });

  it("BUG-097: the Terms and the officer's page promise the periods of the API, never their own", async () => {
    render(await TermsPage(props("en")));
    expect(screen.getByText(/^You can complain about content/)).toHaveTextContent(
      "acknowledges a complaint within 24 hours and aims to resolve it within 7 days.",
    );
    cleanup();

    getLegalPolicies.mockResolvedValue({ status: "unavailable" });
    render(await TermsPage(props("en")));
    expect(screen.getByText(/^You can complain about content/)).toHaveTextContent(
      "acknowledges a complaint and aims to resolve it.",
    );
    cleanup();
    render(await GrievanceOfficerPage(props("en")));
    expect(screen.getByText("We acknowledge your complaint.")).toBeInTheDocument();
  });

  it("names the officer and the 24 hour and 7 day promises, with no version of its own", async () => {
    render(await GrievanceOfficerPage(props("en")));

    expect(screen.getByText(/Grievance Officer \(to be named\)/)).toBeInTheDocument();
    expect(screen.getByText("We acknowledge your complaint within 24 hours.")).toBeInTheDocument();
    expect(screen.getByText(/^We aim to resolve it within 7 days\./)).toBeInTheDocument();
    expect(screen.queryByText(/^Version/)).not.toBeInTheDocument();
  });

  it.each([
    [TermsPage, "terms"],
    [PrivacyPage, "privacy"],
    [GrievanceOfficerPage, "grievance-officer"],
    [AboutPage, "about"],
    [RankingPage, "how-results-are-ordered"],
    [VerifiedBusinessPage, "verified-business"],
  ])("leads back to the site, and from Sign in back to it: %# (BUG-052)", async (Page, name) => {
    startAs(GUEST);
    render(await Page(props("en")));

    expect(screen.getByRole("link", { name: BRAND_NAME })).toHaveAttribute("href", "/en");
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      `/en/signin?returnTo=%2Fen%2Flegal%2F${name}`,
    );
  });

  it("says the officer, and a version, are unavailable rather than inventing them", async () => {
    getLegalPolicies.mockResolvedValue({ status: "unavailable" });

    render(await PrivacyPage(props("en")));
    expect(screen.getByText(/Version details are unavailable/)).toBeInTheDocument();
    cleanup();
    for (const Page of [TermsPage, PrivacyPage, GrievanceOfficerPage, AboutPage]) {
      const { unmount } = render(await Page(props("en")));

      expect(screen.getByText(/contact is unavailable right now/)).toBeInTheDocument();
      expect(screen.getByText(/company's details are unavailable right now/)).toBeInTheDocument();
      unmount();
    }
  });

  it.each([TermsPage, PrivacyPage, GrievanceOfficerPage, AboutPage])(
    "BUG-098: names the company, its office, its number and customer care: %#",
    async (Page) => {
      render(await Page(props("en")));

      const company = screen.getByText(/^Example Services Private Limited/);
      expect(company).toHaveTextContent("Registered office: 1 Test Road, Bengaluru 560001");
      expect(company).toHaveTextContent("Company number (CIN): U00000KA2027PTC000000");
      expect(screen.getByRole("link", { name: "care@example.invalid" })).toHaveAttribute(
        "href",
        "mailto:care@example.invalid",
      );
      expect(screen.getByText(/^Customer care:/)).toHaveTextContent("Phone: 080 0000 0000");
      expect(screen.getByText(/^Grievance Officer: /)).toHaveTextContent(
        "Address: 2 Test Road, Bengaluru 560001",
      );
    },
  );

  it("BUG-098: an API older than the page gives the officer without an address", async () => {
    const { name, email } = legal.grievanceOfficer;
    const older = { ...legal, grievanceOfficer: { name, email }, operator: undefined };
    getLegalPolicies.mockResolvedValue({ status: "found", value: older });

    render(await AboutPage(props("en")));

    expect(screen.getByText(/^Grievance Officer: /)).not.toHaveTextContent("Address:");
    expect(screen.getByText(/company's details are unavailable right now/)).toBeInTheDocument();
  });

  it("BUG-099: says the groups, then the five things in order, and that none is bought", async () => {
    render(await RankingPage(props("en")));

    const [groups, factors] = screen
      .getAllByRole("list")
      .filter((list) => list.tagName === "OL")
      .map((list) => [...list.querySelectorAll("li")].map((item) => item.textContent));
    expect(groups).toHaveLength(5);
    expect(groups.at(-1)).toMatch(/^Businesses that may sell it .* always last\.$/);
    expect(factors).toEqual(
      RANKING_FACTORS.map(({ title }) => expect.stringMatching(new RegExp(`^${title}\\.`))),
    );
    // Freshness and trust weigh the same, and only the second of them says so.
    expect(factors.map((text) => text!.includes("as much as the one above it"))).toEqual(
      RANKING_FACTORS.map(({ isEqualToPrevious }) => isEqualToPrevious),
    );
    expect(screen.getByText("The order can't be bought.").parentElement).toHaveTextContent(
      "No payment, plan or advertisement is part of it.",
    );
  });

  it("BUG-101: says what was checked, and that no licence and no quality was", async () => {
    render(await VerifiedBusinessPage(props("en")));

    expect(screen.getByText(/^A paper that shows who runs the business/)).toBeInTheDocument();
    const unchecked = screen.getByRole("heading", { name: "What we don't check" });
    expect(unchecked.nextElementSibling).toHaveTextContent(
      "Whether the business holds the licences its trade needs.",
    );
    expect(unchecked.nextElementSibling).toHaveTextContent("The quality of its work");
    expect(screen.getByText(/This mark is free\./)).toBeInTheDocument();
  });

  it("says a version the API doesn't list is unavailable", async () => {
    getLegalPolicies.mockResolvedValue({ status: "found", value: { ...legal, policies: [] } });

    render(await TermsPage(props("en")));

    expect(screen.getByText(/Version details are unavailable/)).toBeInTheDocument();
  });

  it.each([
    [TermsPage, "/en/legal/terms"],
    [PrivacyPage, "/en/legal/privacy"],
    [GrievanceOfficerPage, "/en/legal/grievance-officer"],
    [AboutPage, "/en/legal/about"],
    [RankingPage, "/en/legal/how-results-are-ordered"],
    [VerifiedBusinessPage, "/en/legal/verified-business"],
  ])(
    "moves the Kannada page to %# English (308), Kannada being deferred",
    async (Page, location) => {
      await expectRedirect(Page(props("kn")), location);
    },
  );

  it("answers 404 for a locale that doesn't exist", async () => {
    await expectNotFound(TermsPage(props("fr")));
  });
});
