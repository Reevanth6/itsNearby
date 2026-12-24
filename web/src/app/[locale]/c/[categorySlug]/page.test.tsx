import { render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import { searchPageOf } from "@/lib/search-answer";
import { expectNotFound } from "@/test/expect-not-found";
import { offerCard, providerCard, searchAnswer } from "@/test/search";
import CategoryLocalityPage, { generateMetadata as pairMetadata } from "./[localitySlug]/page";
import CategoryCityPage, { generateMetadata as cityMetadata } from "./page";

// ST-042 (design §5, SCR-WC-03/04, 02 §4.2, UX-WEB-01, LOC-05): the category pages as rendered.
const api = vi.hoisted(() => ({
  getCategoryBySlug: vi.fn(),
  getLocalityBySlug: vi.fn(),
  getCategoryAreas: vi.fn(),
  pairCount: vi.fn(),
  getCategoryListing: vi.fn(),
}));
vi.mock("@/lib/category-page-api", () => api);

const plumbing = { id: "cat-1", slug: "plumbing", name: "Plumbing", ancestors: [] };
const jayanagar = { id: "loc-1", name: "Jayanagar", slug: "jayanagar" };
const places = searchPageOf(
  searchAnswer([
    providerCard({ name: "Ravi </script><script>alert(1)</script>", slug: "ravi-plumbing" }),
    offerCard({ name: "Sharma Hardware", contactAccess: "SIGN_IN_REQUIRED" }),
  ]),
)!.cards.map((card) => ({ ...card, contact: null }));

const cityParams = (locale = "en") => ({
  params: Promise.resolve({ locale, categorySlug: "plumbing" }),
});
const pairParams = (locale = "en") => ({
  params: Promise.resolve({ locale, categorySlug: "plumbing", localitySlug: "jayanagar" }),
});

beforeEach(() => {
  api.getCategoryBySlug.mockReset().mockResolvedValue({ status: "found", value: plumbing });
  api.getLocalityBySlug.mockReset().mockResolvedValue({ status: "found", value: jayanagar });
  api.getCategoryAreas.mockReset().mockResolvedValue({ status: "found", value: [] });
  api.pairCount.mockReset().mockResolvedValue({ status: "found", value: 4 });
  api.getCategoryListing.mockReset().mockResolvedValue({ status: "found", value: places });
  vi.stubEnv("WEB_SITE_URL", "https://www.example.com");
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("the city page (SCR-WC-03)", () => {
  it("titles the page and lists the places as cards linking to their pages", async () => {
    const { container } = render(await CategoryCityPage(cityParams()));

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Plumbing in Bengaluru");
    expect(screen.getByText(/^2 places/)).toBeInTheDocument();
    const list = screen.getAllByRole("list").find((element) => element.className === "results")!;
    const links = within(list).getAllByRole("link");
    expect(links.map((link) => link.getAttribute("href"))).toEqual([
      "/en/b/ravi-plumbing-0193d000-0000-7000-8000-000000000002",
      "/en/b/0193d000-0000-7000-8000-000000000001/o/0193c000-0000-7000-8000-000000000001",
    ]);
    // Guests' cards here carry no actions: Call and Directions live on the profile.
    expect(container.querySelector(".card-actions")).toBeNull();
  });

  it("lists the category's areas by name, linking to their pages (DEC-043)", async () => {
    api.getCategoryAreas.mockResolvedValue({
      status: "found",
      value: [
        { localitySlug: "jayanagar", localityName: "ಜಯನಗರ", firstPartyCount: 9 },
        { localitySlug: "sidhartha-colony", localityName: "Sidhartha Colony", firstPartyCount: 4 },
      ],
    });

    render(await CategoryCityPage(cityParams("kn")));

    const section = screen.getByRole("region", { name: "ಪ್ರದೇಶವಾರು Plumbing" });
    expect(within(section).getByRole("heading", { level: 2 })).toBeInTheDocument();
    const links = within(within(section).getByRole("list")).getAllByRole("link");
    // Names only: a count from the daily table could disagree with the page (UX review §17).
    expect(links.map((link) => [link.textContent, link.getAttribute("href")])).toEqual([
      ["ಜಯನಗರ", "/kn/c/plumbing/jayanagar"],
      ["Sidhartha Colony", "/kn/c/plumbing/sidhartha-colony"],
    ]);
    expect(await cityMetadata(cityParams("kn"))).toMatchObject({
      robots: { index: true, follow: true },
    });
  });

  it("has no areas section when the category has none", async () => {
    render(await CategoryCityPage(cityParams()));

    expect(screen.queryByRole("heading", { level: 2, name: /by area/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("region")).not.toBeInTheDocument();
  });

  it("writes an ItemList that a provider's name can't close (S-4)", async () => {
    const { container } = render(await CategoryCityPage(cityParams()));

    const script = container.querySelector('script[type="application/ld+json"]')!;
    expect(script.innerHTML).not.toContain("</script>");
    expect(JSON.parse(script.innerHTML)).toMatchObject({
      "@type": "ItemList",
      itemListElement: [{ position: 1 }, { position: 2, name: "Sharma Hardware" }],
    });
  });

  it("gives its metadata", async () => {
    expect(await cityMetadata(cityParams("kn"))).toMatchObject({
      title: `ಬೆಂಗಳೂರಿನಲ್ಲಿ Plumbing | ${BRAND_NAME}`,
      alternates: { canonical: "/kn/c/plumbing" },
      robots: { index: false, follow: true },
    });
  });

  it("is not found for an unknown category", async () => {
    api.getCategoryBySlug.mockResolvedValue({ status: "notFound" });

    await expectNotFound(CategoryCityPage(cityParams()));
  });

  it("says it couldn't load when the API is unavailable", async () => {
    api.getCategoryListing.mockResolvedValue({ status: "unavailable" });

    render(await CategoryCityPage(cityParams("kn")));

    expect(screen.getByText(/^ಈ ಪುಟವನ್ನು ತರಲಾಗಲಿಲ್ಲ\./)).toBeVisible();
    expect(screen.queryByRole("heading", { level: 1 })).not.toBeInTheDocument();
  });
});

describe("the pair page (SCR-WC-04)", () => {
  it("lists the pair's places under its title", async () => {
    render(await CategoryLocalityPage(pairParams()));

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Plumbing near Jayanagar, Bengaluru",
    );
    expect(screen.getByRole("link", { name: "Crompton ceiling fan 1200 mm" })).toBeInTheDocument();
    // Counted, but only 2 places on the page now (02 §4.2).
    expect(await pairMetadata(pairParams())).toMatchObject({
      robots: { index: false, follow: true },
    });
  });

  it("says no places are listed yet and offers the city page, with no ItemList", async () => {
    api.pairCount.mockResolvedValue({ status: "found", value: null });

    const { container } = render(await CategoryLocalityPage(pairParams()));

    expect(screen.getByText("No places listed here yet")).toBeVisible();
    expect(screen.getByRole("link", { name: "Search all of Bengaluru" })).toHaveAttribute(
      "href",
      "/en/c/plumbing",
    );
    expect(container.querySelector('script[type="application/ld+json"]')).toBeNull();
    expect(await pairMetadata(pairParams())).toMatchObject({
      robots: { index: false, follow: true },
    });
  });

  it("says no places on a city page without any, with no link to itself", async () => {
    api.getCategoryListing.mockResolvedValue({ status: "found", value: [] });

    render(await CategoryCityPage(cityParams()));

    expect(screen.getByText("No places listed here yet")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Search all of Bengaluru" })).not.toBeInTheDocument();
  });
});
