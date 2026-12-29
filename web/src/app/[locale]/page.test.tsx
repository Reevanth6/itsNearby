import { render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { Cluster, Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import { expectNotFound } from "@/test/expect-not-found";
import Home, { generateMetadata } from "./page";

const getClusters = vi.hoisted(() =>
  vi.fn<(lang: string, options: { shortcuts: boolean }) => Promise<Lookup<Cluster[]>>>(),
);
vi.mock("@/lib/api", () => ({ getClusters }));
// ST-024: the location chip asks for the approximate area from the browser.
vi.mock("@/lib/location-api", () => ({ getApproximateArea: () => Promise.resolve(null) }));

const homeServices: Cluster = { code: "HOME_SERVICES", name: "Home services", isRestricted: false };
const applianceRepair: Cluster = {
  code: "APPLIANCE_REPAIR",
  name: "Appliance repair",
  isRestricted: false,
};

async function renderHome(locale: string) {
  render(await Home({ params: Promise.resolve({ locale }) }));
}

function shortcutNames() {
  return within(screen.getByRole("list"))
    .getAllByRole("link")
    .map((link) => link.textContent);
}

describe("customer home (SCR-WC, D009)", () => {
  it("shows the search box, then the shortcuts in order and All categories last", async () => {
    getClusters.mockResolvedValue({ status: "found", value: [homeServices, applianceRepair] });

    await renderHome("en");

    expect(screen.getByRole("search")).toHaveAttribute("action", "/en/search");
    expect(
      screen.getByRole("combobox", { name: "Search a product, service or shop" }),
    ).toBeVisible();
    expect(getClusters).toHaveBeenCalledWith("en", { shortcuts: true });
    expect(shortcutNames()).toEqual(["Home services", "Appliance repair", "All categories"]);
    expect(screen.getByRole("link", { name: "Home services" })).toHaveAttribute(
      "href",
      "/en/categories?cluster=HOME_SERVICES",
    );
    expect(screen.getByRole("link", { name: "All categories" })).toHaveAttribute(
      "href",
      "/en/categories",
    );
    expect(screen.queryByText("We couldn't load categories. Try again shortly.")).toBeNull();
    // ST-024: the location chip names where searches start from (LOC-01.9).
    expect(
      await screen.findByRole("button", { name: "Choose your area, search location" }),
    ).toBeVisible();
    // ST-013: guests can sign in from the header and come back here.
    expect(await screen.findByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fen",
    );
  });

  it("renders in Kannada with a switch back to English", async () => {
    getClusters.mockResolvedValue({ status: "found", value: [] });

    await renderHome("kn");

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "ಬೆಂಗಳೂರಿನಲ್ಲಿ ನಿಮ್ಮ ಹತ್ತಿರದ ಉತ್ಪನ್ನಗಳು, ಅಂಗಡಿಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ಹುಡುಕಿ",
    );
    const languageSwitch = screen.getByRole("link", { name: "English" });
    expect(languageSwitch).toHaveAttribute("href", "/en");
    // WCAG 2.1 AA 3.1.2: the English label on a Kannada page is marked as English.
    expect(languageSwitch).toHaveAttribute("lang", "en");
    expect(languageSwitch).toHaveAttribute("hreflang", "en");
    expect(screen.getByRole("link", { name: "ವ್ಯಾಪಾರಗಳಿಗಾಗಿ" })).toHaveAttribute(
      "href",
      "/kn/for-business",
    );
    expect(screen.getByRole("link", { name: BRAND_NAME })).toHaveAttribute("href", "/kn");
    expect(getClusters).toHaveBeenCalledWith("kn", { shortcuts: true });
  });

  it("still offers All categories when no shortcut is set", async () => {
    getClusters.mockResolvedValue({ status: "found", value: [] });

    await renderHome("kn");

    expect(shortcutNames()).toEqual(["ಎಲ್ಲಾ ವರ್ಗಗಳು"]);
    expect(screen.queryByText(/ವರ್ಗಗಳನ್ನು ತೆರೆಯಲಾಗಲಿಲ್ಲ/)).toBeNull();
  });

  it("says categories couldn't load when the API is unavailable", async () => {
    getClusters.mockResolvedValue({ status: "unavailable" });

    await renderHome("en");

    expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
    expect(shortcutNames()).toEqual(["All categories"]);
  });

  it("returns 404 for an unsupported locale without calling the API", async () => {
    await expectNotFound(Home({ params: Promise.resolve({ locale: "fr" }) }));
    expect(getClusters).not.toHaveBeenCalled();
  });
});

// BUG-043 (02 §4.2, the Home row): the name in results, the search box, and one address.
describe("what the home page tells search engines", () => {
  afterEach(() => vi.unstubAllEnvs());

  it("says which site it is and how to search it", async () => {
    vi.stubEnv("WEB_SITE_URL", "https://www.example.com");
    getClusters.mockResolvedValue({ status: "found", value: [] });
    const { container } = render(await Home({ params: Promise.resolve({ locale: "en" }) }));

    const data = container.querySelector('script[type="application/ld+json"]')!.innerHTML;
    expect(JSON.parse(data)).toEqual({
      "@context": "https://schema.org",
      "@type": "WebSite",
      name: BRAND_NAME,
      url: "https://www.example.com/en",
      inLanguage: "en-IN",
      potentialAction: {
        "@type": "SearchAction",
        target: {
          "@type": "EntryPoint",
          urlTemplate: "https://www.example.com/en/search?q={search_term_string}",
        },
        "query-input": "required name=search_term_string",
      },
    });
  });

  it("has a title, a canonical address and the branded picture", async () => {
    vi.stubEnv("WEB_SITE_URL", "https://www.example.com");

    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "en" }) });

    const title = `${BRAND_NAME} – Find products, shops and services near you in Bengaluru`;
    expect(metadata).toMatchObject({
      title,
      alternates: { canonical: "/en", languages: { "x-default": "/en" } },
      openGraph: { title, images: [{ url: "/brand/share-card.png", width: 1200, height: 630 }] },
      twitter: { card: "summary_large_image" },
    });
    expect(metadata.metadataBase?.toString()).toBe("https://www.example.com/");
  });

  it("names the Kannada page's own address, and nothing for an unknown language", async () => {
    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "kn" }) });

    expect(metadata.alternates?.canonical).toBe("/kn");
    expect(metadata.openGraph).toMatchObject({ locale: "kn_IN" });
    expect(await generateMetadata({ params: Promise.resolve({ locale: "fr" }) })).toEqual({});
  });
});
