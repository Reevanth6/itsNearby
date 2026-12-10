import { render, screen } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { SearchedCategory } from "@/components/search/SearchResults";
import type { CategoryDetail, Lookup } from "@/lib/api";
import { expectNotFound } from "@/test/expect-not-found";
import LoadingSearch from "./loading";
import Search, { metadata } from "./page";

// ST-035 (SCR-WC-02, DEC-026, DEC-027 step 1): the server's part of the results page: the frame,
// the category, and what the page offers while nothing is typed.

const results = vi.hoisted(() => ({ category: undefined as SearchedCategory | null | undefined }));
vi.mock("@/components/search/SearchResults", () => ({
  SearchResults: ({ category, start }: { category: SearchedCategory | null; start: ReactNode }) => {
    results.category = category;
    return <>{start}</>;
  },
}));
const api = vi.hoisted(() => ({
  getCategory: vi.fn<(id: string, lang: string) => Promise<unknown>>(),
  getClusters: vi.fn<(lang: string, filter: { shortcuts: boolean }) => Promise<unknown>>(),
}));
vi.mock("@/lib/api", () => ({ getCategory: api.getCategory, getClusters: api.getClusters }));
const route = vi.hoisted(() => ({ locale: "en" }));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useParams: () => route,
}));

const ID = "0193b000-0000-7000-8000-00000000001a";

async function open(searchParams: Record<string, string | string[]>, locale = "en") {
  render(
    await Search({
      params: Promise.resolve({ locale }),
      searchParams: Promise.resolve(searchParams),
    }),
  );
}

beforeEach(() => {
  api.getCategory.mockReset();
  api.getClusters.mockReset().mockResolvedValue({ status: "found", value: [] });
  results.category = undefined;
});

describe("the results page's frame", () => {
  it("is never indexed, and its links are followed (02 §4.2)", () => {
    expect(metadata.robots).toEqual({ index: false, follow: true });
  });

  it.each<[Lookup<CategoryDetail>, Omit<SearchedCategory, "id">]>([
    [
      { status: "found", value: { name: "ಪ್ಲಂಬಿಂಗ್" } as CategoryDetail },
      { isKnown: true, name: "ಪ್ಲಂಬಿಂಗ್" },
    ],
    [{ status: "notFound" }, { isKnown: false, name: null }],
    [{ status: "unavailable" }, { isKnown: true, name: null }],
  ])("names the URL's category in the page's language: %o", async (lookup, category) => {
    api.getCategory.mockResolvedValue(lookup);

    await open({ categoryId: ID.toUpperCase() }, "kn");

    expect(api.getCategory).toHaveBeenCalledWith(ID, "kn");
    expect(results.category).toEqual({ id: ID, ...category });
  });

  it.each([{}, { categoryId: "plumbing" }, { categoryId: [ID, ID] }])(
    "looks up nothing but a category id: %o",
    async (searchParams) => {
      await open(searchParams as Record<string, string>);

      expect(api.getCategory).not.toHaveBeenCalled();
      expect(results.category).toBeNull();
    },
  );

  it("renders the home's shortcuts for when nothing is typed, in the page's language", async () => {
    const homeServices = { code: "HOME_SERVICES", name: "ಮನೆ ಸೇವೆಗಳು", isRestricted: false };
    api.getClusters.mockResolvedValue({ status: "found", value: [homeServices] });

    await open({}, "kn");

    expect(api.getClusters).toHaveBeenCalledWith("kn", { shortcuts: true });
    expect(screen.getByRole("heading", { level: 2 })).toHaveTextContent("ವರ್ಗಗಳನ್ನು ನೋಡಿ");
    expect(screen.getByRole("link", { name: "ಮನೆ ಸೇವೆಗಳು" })).toHaveAttribute(
      "href",
      "/kn/categories?cluster=HOME_SERVICES",
    );
    expect(screen.getByRole("link", { name: "ಎಲ್ಲಾ ವರ್ಗಗಳು" })).toHaveAttribute(
      "href",
      "/kn/categories",
    );
  });

  it("says so when the shortcuts can't be loaded, and still offers All categories", async () => {
    api.getClusters.mockResolvedValue({ status: "unavailable" });

    await open({ q: "fan" });

    expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
    expect(screen.getByRole("link", { name: "All categories" })).toHaveAttribute(
      "href",
      "/en/categories",
    );
  });

  it("returns 404 for an unsupported locale", async () => {
    await expectNotFound(
      Search({ params: Promise.resolve({ locale: "fr" }), searchParams: Promise.resolve({}) }),
    );
  });
});

describe("on the way to the results", () => {
  it.each([
    ["en", "Searching…"],
    ["kn", "ಹುಡುಕಲಾಗುತ್ತಿದೆ…"],
  ])("the skeleton shows at once (%s)", (locale, text) => {
    route.locale = locale;
    render(<LoadingSearch />);

    expect(screen.getByRole("status")).toHaveTextContent(text);
  });
});
