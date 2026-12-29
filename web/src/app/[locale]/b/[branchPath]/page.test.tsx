import { cleanup, render, screen } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { PublicBranch } from "@/lib/profile-api";
import { expectNotFound } from "@/test/expect-not-found";
import { branchId, serviceArea, storefront } from "@/test/profile";
import { apiOffers } from "@/test/public-offers";
import BranchProfile, { generateMetadata } from "./page";

// ST-042 (design §2-§3, SCR-WC-05, UX-WEB-01..04, LOC-05, ADR-12): the branch profile page.
const getPublicBranch = vi.hoisted(() =>
  vi.fn<(id: string, locale: string) => Promise<Lookup<PublicBranch>>>(),
);
vi.mock("@/lib/profile-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/profile-api")>()),
  getPublicBranch,
}));

vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => ({ back: vi.fn() }),
}));

// The actions read contacts in the browser; their own tests cover them. Here: what the page passes.
vi.mock("@/components/profile/ContactActions", () => ({
  ContactActions: (props: object) => (
    <div data-testid="contact-actions" data-props={JSON.stringify(props)} />
  ),
}));

function contactActionsProps(): unknown {
  return JSON.parse(screen.getByTestId("contact-actions").dataset.props ?? "null");
}

const canonical = `sharma-hardware-${branchId}`;

function pageProps(locale: string, branchPath: string, action?: string | string[]) {
  return {
    params: Promise.resolve({ locale, branchPath }),
    searchParams: Promise.resolve(action === undefined ? {} : { action }),
  };
}

async function renderProfile(locale: string, branchPath = canonical) {
  render(await BranchProfile(pageProps(locale, branchPath)));
}

async function expectRedirect(rendering: Promise<unknown>, location: string) {
  // Next signals permanentRedirect with an error whose digest holds the location and 308.
  await expect(rendering).rejects.toMatchObject({
    digest: expect.stringMatching(new RegExp(`;${location.replace(/[?]/g, "\\?")};308;`)),
  });
}

beforeEach(() => {
  getPublicBranch.mockResolvedValue({ status: "found", value: storefront() });
  vi.stubEnv("WEB_SITE_URL", "https://www.example.com");
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("what the business sells (ST-066)", () => {
  it("comes before the hours (ST-097c), from the profile's own answer, with the list's path", async () => {
    getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({ offersPreview: apiOffers(10) }),
    });
    await renderProfile("en");
    const headings = screen.getAllByRole("heading", { level: 2 }).map((it) => it.textContent);
    expect(headings).toEqual(["Products and services", "Opening hours"]);
    expect(screen.getByRole("link", { name: /^See all products/ })).toHaveAttribute(
      "href",
      `/en/b/${canonical}/offers`,
    );
  });

  it("says when nothing is listed, and is left out once the business has closed", async () => {
    await renderProfile("en");
    expect(screen.getByText("No products or services listed yet.")).toBeVisible();
    cleanup();
    getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({
        operationalStatus: "PERMANENTLY_CLOSED",
        offersPreview: apiOffers(3),
      }),
    });
    await renderProfile("en");
    expect(screen.queryByText("Products and services")).toBeNull();
    expect(screen.queryByText("Fan 1")).toBeNull();
  });
});

describe("branch profile page", () => {
  it("shows the branch from its guest answer in the page language", async () => {
    await renderProfile("kn");

    expect(getPublicBranch).toHaveBeenCalledWith(branchId, "kn");
    const heading = screen.getByRole("heading", { level: 1 });
    expect(heading).toHaveTextContent("ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್");
    expect(screen.getByRole("heading", { name: "ತೆರೆಯುವ ಸಮಯ" })).toBeInTheDocument();
  });

  it.each([
    ["the id alone", branchId, `/en/b/${canonical}`],
    ["an old slug", `old-name-${branchId}`, `/en/b/${canonical}`],
    ["an upper-case id", `sharma-hardware-${branchId.toUpperCase()}`, `/en/b/${canonical}`],
  ])("redirects %s to the canonical path with 308 (UX-WEB-02)", async (_label, path, location) => {
    await expectRedirect(BranchProfile(pageProps("en", path)), location);
  });

  it("keeps a pending action through the redirect, and only call or directions (S-3)", async () => {
    await expectRedirect(
      BranchProfile(pageProps("en", branchId, "directions")),
      `/en/b/${canonical}?action=directions`,
    );
    await expectRedirect(
      BranchProfile(pageProps("en", branchId, ["call", "x"])),
      `/en/b/${canonical}?action=call`,
    );
    await expectRedirect(
      BranchProfile(pageProps("en", branchId, "tel:+911234567890")),
      `/en/b/${canonical}`,
    );
  });

  it.each([
    ["a locale that isn't served", "fr", canonical],
    ["a path without an id", "en", "sharma-hardware"],
  ])("is not found for %s, without asking the API", async (_label, locale, path) => {
    await expectNotFound(BranchProfile(pageProps(locale, path)));
    expect(getPublicBranch).not.toHaveBeenCalled();
  });

  it("gives the contact actions the branch, its path and the pending action", async () => {
    render(await BranchProfile(pageProps("kn", canonical, "directions")));

    expect(contactActionsProps()).toEqual({
      locale: "kn",
      branchId,
      name: "ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್",
      returnPath: `/kn/b/${canonical}`,
      locationType: "STOREFRONT",
      isPermanentlyClosed: false,
      hasPhone: true,
      hasWebsite: false,
      pendingAction: "directions",
    });
  });

  it("tells the contact actions a branch has no number (BUG-035)", async () => {
    getPublicBranch.mockResolvedValue({ status: "found", value: storefront({ hasPhone: false }) });
    await renderProfile("en");

    expect(contactActionsProps()).toMatchObject({ hasPhone: false });
  });

  it("tells the contact actions that a branch has a website (ST-121)", async () => {
    getPublicBranch.mockResolvedValue({ status: "found", value: storefront({ hasWebsite: true }) });
    await renderProfile("en");

    expect(contactActionsProps()).toMatchObject({ hasWebsite: true });
  });

  it("tells the contact actions a branch is permanently closed (SCR-MC-07)", async () => {
    getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({ operationalStatus: "PERMANENTLY_CLOSED" }),
    });
    await renderProfile("en");

    expect(contactActionsProps()).toMatchObject({ isPermanentlyClosed: true, pendingAction: null });
  });

  it("is not found for a branch that isn't public (SCR-MC-07)", async () => {
    getPublicBranch.mockResolvedValue({ status: "notFound" });

    await expectNotFound(BranchProfile(pageProps("en", canonical)));
  });

  it("says it couldn't load when the API is unavailable", async () => {
    getPublicBranch.mockResolvedValue({ status: "unavailable" });

    await renderProfile("en");

    expect(
      screen.getByText("We couldn't load this business. Try again shortly."),
    ).toBeInTheDocument();
    expect(await generateMetadata(pageProps("en", canonical))).toEqual({
      robots: { index: false, follow: true },
    });
  });

  it("writes LocalBusiness JSON-LD that a provider's text can't close (S-4)", async () => {
    getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({ description: "</script><script>alert(1)</script>" }),
    });

    const html = renderToString(await BranchProfile(pageProps("en", canonical)));

    const block = /<script type="application\/ld\+json">(.*?)<\/script>/.exec(html);
    expect(block).not.toBeNull();
    expect(JSON.parse(block![1])).toMatchObject({
      "@type": "LocalBusiness",
      url: `https://www.example.com/en/b/${canonical}`,
      description: "</script><script>alert(1)</script>",
    });
    expect(html).not.toContain("<script>alert(1)");
  });
});

describe("branch profile metadata (02 §4.2, UX-WEB-01)", () => {
  it("titles by name and primary category, with canonical and hreflang links", async () => {
    const metadata = await generateMetadata(pageProps("en", canonical));

    expect(metadata).toMatchObject({
      title: `Sharma Hardware – Hardware shop, Bengaluru | ${BRAND_NAME}`,
      description: "Pipes, taps and fittings.",
      alternates: {
        canonical: `/en/b/${canonical}`,
        languages: {
          "en-IN": `/en/b/${canonical}`,
          "kn-IN": `/kn/b/${canonical}`,
          "x-default": `/en/b/${canonical}`,
        },
      },
      robots: { index: true, follow: true },
      openGraph: {
        title: "Sharma Hardware",
        locale: "en_IN",
        images: [{ url: "/brand/share-card.png" }],
      },
    });
    expect(metadata.metadataBase?.toString()).toBe("https://www.example.com/");
  });

  it("writes a Kannada title, a generated description, and a cut long one", async () => {
    getPublicBranch.mockResolvedValueOnce({
      status: "found",
      value: storefront({ description: "  " }),
    });
    const kannada = await generateMetadata(pageProps("kn", canonical));
    getPublicBranch.mockResolvedValueOnce({
      status: "found",
      value: storefront({ description: "a".repeat(200) }),
    });
    const long = await generateMetadata(pageProps("en", canonical));

    expect(kannada.title).toBe(`ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್ – ಹಾರ್ಡ್‌ವೇರ್ ಅಂಗಡಿ, ಬೆಂಗಳೂರು | ${BRAND_NAME}`);
    const kannadaName = "ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್";
    expect(kannada.description).toBe(
      `${BRAND_NAME} ನಲ್ಲಿ ಬೆಂಗಳೂರಿನ ${kannadaName} ಗೆ ಕರೆ ಮಾಡಿ ಅಥವಾ ದಾರಿ ಪಡೆಯಿರಿ.`,
    );
    expect(kannada.openGraph).toMatchObject({ locale: "kn_IN" });
    expect(long.description).toBe(`${"a".repeat(154)}…`);
  });

  it("titles a branch without categories by its name", async () => {
    getPublicBranch.mockResolvedValue({ status: "found", value: storefront({ categories: [] }) });

    expect((await generateMetadata(pageProps("en", canonical))).title).toBe(
      `Sharma Hardware | ${BRAND_NAME}`,
    );
  });

  it("is noindex once a closed branch's last update is 90+ days old (DEC-042)", async () => {
    getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({
        operationalStatus: "PERMANENTLY_CLOSED",
        lastUpdatedAt: "2020-01-01T00:00:00Z",
      }),
    });

    expect((await generateMetadata(pageProps("en", canonical))).robots).toEqual({
      index: false,
      follow: true,
    });
  });
});

describe("a service area's page holds no location (UX-WEB-04, LOC-05)", () => {
  it("has no point, no address and no phone in its HTML, JSON-LD or metadata", async () => {
    // An answer that wrongly carried a point and an address must still not reach the page.
    const leaky = serviceArea({
      publicLocation: { lat: 12.9876, lon: 77.6543, addressText: "Private 7th Cross" },
      contacts: [{ kind: "PHONE", value: "+919876543210", isPrimary: true }],
    });
    getPublicBranch.mockResolvedValue({ status: "found", value: leaky });
    const path = `ravi-plumbing-${branchId}`;

    const html = renderToString(await BranchProfile(pageProps("en", path)));
    const metadata = JSON.stringify(await generateMetadata(pageProps("en", path)));

    for (const text of [html, metadata]) {
      expect(text).not.toMatch(/12\.98|77\.65|Private 7th Cross|9876543210|latitude|"geo"/);
    }
    expect(html).toContain("Serves: Jayanagar, JP Nagar, BTM Layout, Banashankari");
  });
});
