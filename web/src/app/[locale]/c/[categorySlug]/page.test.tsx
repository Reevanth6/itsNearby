import { render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import { searchPageOf, type ResultCard } from "@/lib/search-answer";
import { expectNotFound } from "@/test/expect-not-found";
import { offerCard, providerCard, providerCards, searchAnswer } from "@/test/search";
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
vi.mock("@/lib/category-page-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/category-page-api")>()),
  ...api,
}));

const plumbing = { id: "cat-1", slug: "plumbing", name: "Plumbing", ancestors: [] };
const jayanagar = { id: "loc-1", name: "Jayanagar", slug: "jayanagar" };
const places = searchPageOf(
  searchAnswer([
    providerCard({ name: "Ravi </script><script>alert(1)</script>", slug: "ravi-plumbing" }),
    offerCard({ name: "Sharma Hardware", contactAccess: "SIGN_IN_REQUIRED" }),
  ]),
)!.cards.map((card) => ({ ...card, contact: null }));

const manyPlaces = (count: number) => searchPageOf(searchAnswer(providerCards(count)))!.cards;
const listed = (cards: ResultCard[], hasMore = false) => ({
  status: "found",
  value: { places: cards, hasMore, counted: { places: cards, hasMore } },
});

const cityParams = (locale = "en", page?: string | string[]) => ({
  params: Promise.resolve({ locale, categorySlug: "plumbing" }),
  searchParams: Promise.resolve({ page }),
});
const pairParams = (locale = "en", page?: string) => ({
  params: Promise.resolve({ locale, categorySlug: "plumbing", localitySlug: "jayanagar" }),
  searchParams: Promise.resolve({ page }),
});

beforeEach(() => {
  api.getCategoryBySlug.mockReset().mockResolvedValue({ status: "found", value: plumbing });
  api.getLocalityBySlug.mockReset().mockResolvedValue({ status: "found", value: jayanagar });
  api.getCategoryAreas.mockReset().mockResolvedValue({ status: "found", value: [] });
  api.pairCount.mockReset().mockResolvedValue({ status: "found", value: 4 });
  api.getCategoryListing.mockReset().mockResolvedValue(listed(places));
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
    const titles = within(list).getAllByRole("heading", { level: 3 });
    const links = titles.map((title) => within(title).getByRole("link"));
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
    // The questions' region is the only one.
    expect(screen.getAllByRole("region")).toHaveLength(1);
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

describe("a category's further pages (02 §7, ST-119 slice 6)", () => {
  const pager = () => screen.getByRole("navigation", { name: "Pages" });
  const pagerLinks = () =>
    within(pager())
      .getAllByRole("link")
      .map((link) => [link.textContent, link.getAttribute("rel"), link.getAttribute("href")]);

  it("links the first page to the second", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(45)));

    render(await CategoryCityPage(cityParams()));

    expect(within(pager()).getByText("Page 1")).toBeVisible();
    expect(pagerLinks()).toEqual([["Next ›", "next", "/en/c/plumbing?page=2"]]);
    expect(screen.getByText("45 places")).toBeInTheDocument();
  });

  it("shows page 2 with its places, numbered on, and a way back and on", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(45)));

    const { container } = render(await CategoryCityPage(cityParams("en", "2")));

    const titles = within(container.querySelector<HTMLElement>("ul.results")!).getAllByRole("link");
    expect(titles).toHaveLength(20);
    expect(titles[0]).toHaveTextContent("Place 21");
    expect(pagerLinks()).toEqual([
      ["‹ Previous", "prev", "/en/c/plumbing"],
      ["Next ›", "next", "/en/c/plumbing?page=3"],
    ]);
    // The arrows are for the eye: the links are named by their words alone.
    expect(within(pager()).getByRole("link", { name: "Previous" })).toBeInTheDocument();
    expect(within(pager()).getByRole("link", { name: "Next" })).toBeInTheDocument();
    const script = container.querySelector('script[type="application/ld+json"]')!;
    expect(JSON.parse(script.innerHTML).itemListElement[0]).toMatchObject({
      position: 21,
      name: "Place 21",
    });
    expect(await cityMetadata(cityParams("en", "2"))).toMatchObject({
      alternates: { canonical: "/en/c/plumbing?page=2" },
    });
  });

  it("ends at the last page, near a locality too", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(45)));

    render(await CategoryLocalityPage(pairParams("en", "3")));

    expect(within(pager()).getByText("Page 3")).toBeVisible();
    expect(pagerLinks()).toEqual([["‹ Previous", "prev", "/en/c/plumbing/jayanagar?page=2"]]);
    expect(await pairMetadata(pairParams("en", "3"))).toMatchObject({
      alternates: { canonical: "/en/c/plumbing/jayanagar?page=3" },
    });
  });

  it("has no way to other pages when all the places are on one", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(20)));

    render(await CategoryCityPage(cityParams()));

    expect(screen.queryByRole("navigation", { name: "Pages" })).not.toBeInTheDocument();
  });

  it("is not found for a page given twice", async () => {
    api.getCategoryListing.mockResolvedValue(listed(manyPlaces(45)));

    await expectNotFound(CategoryCityPage(cityParams("en", ["2", "3"])));
  });
});

describe("the questions (02 §7, ST-119 slice 6)", () => {
  it("answers four under the places, the first two open", async () => {
    render(await CategoryCityPage(cityParams()));

    const section = screen.getByRole("region", { name: "Good to know" });
    const questions = [...section.querySelectorAll("details")];
    expect(
      questions.map((details) => [details.querySelector("summary")!.textContent, details.open]),
    ).toEqual([
      ["What does “Verified business” mean?", true],
      ["Are these results paid for?", true],
      [`Does ${BRAND_NAME} charge me?`, false],
      ["Are these prices final?", false],
    ]);
    // D010, DEC-114: the order isn't paid for; an advertisement would be marked, and not one of
    // "these results", so the "No" holds on a page that shows one.
    expect(section).toHaveTextContent(
      "Payment never changes that order. Advertisements, when we add them, will be marked “Ad” " +
        "and shown apart from these results.",
    );
    expect(section).toHaveTextContent(`${BRAND_NAME} takes no payment and no booking.`);
    // BUG-099, BUG-101: the two open answers lead to the whole of it.
    const more = within(section).getAllByRole("link");
    expect(more.map((link) => [link.textContent, link.getAttribute("href")])).toEqual([
      ["What this means", "/en/legal/verified-business"],
      ["How results are ordered", "/en/legal/how-results-are-ordered"],
    ]);
  });

  it("asks nothing where no place is listed", async () => {
    api.getCategoryListing.mockResolvedValue(listed([]));

    render(await CategoryCityPage(cityParams()));

    expect(screen.queryByRole("region", { name: "Good to know" })).not.toBeInTheDocument();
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
    api.getCategoryListing.mockResolvedValue(listed([]));

    render(await CategoryCityPage(cityParams()));

    expect(screen.getByText("No places listed here yet")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Search all of Bengaluru" })).not.toBeInTheDocument();
  });
});
