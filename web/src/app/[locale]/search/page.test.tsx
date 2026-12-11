import { render, screen } from "@testing-library/react";
import { isValidElement, Suspense, type ReactElement, type ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { SearchedCategory } from "@/components/search/SearchResults";
import { StartSuggestions } from "@/components/search/StartSuggestions";
import type { CategoryDetail, Lookup } from "@/lib/api";
import { expectNotFound } from "@/test/expect-not-found";
import LoadingSearch from "./loading";
import Search, { metadata } from "./page";

// ST-035 (SCR-WC-02, DEC-026, DEC-027 step 1): the server's part of the results page: the frame,
// the category, and what the page offers while nothing is typed.

type FrameProps = { category: SearchedCategory | null; startSuggestions: ReactNode };
const results = vi.hoisted(() => ({
  category: undefined as SearchedCategory | null | undefined,
  startSuggestions: undefined as ReactNode,
}));
vi.mock("@/components/search/SearchResults", () => ({
  // The frame, without what it is handed for later: the client decides whether that shows.
  SearchResults: ({ category, startSuggestions }: FrameProps) => {
    Object.assign(results, { category, startSuggestions });
    return null;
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
  api.getClusters.mockReset();
  Object.assign(results, { category: undefined, startSuggestions: undefined });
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

  it("hands over what to offer while nothing is typed, and doesn't wait for it", async () => {
    // DEC-026 item 1: the browser can't send a search before the frame has arrived, so the frame
    // asks the API for nothing a typed search doesn't need.
    await open({ q: "fan" }, "kn");

    expect(api.getClusters).not.toHaveBeenCalled();
    const boundary = results.startSuggestions as ReactElement<{
      fallback: ReactNode;
      children: ReactNode;
    }>;
    expect(isValidElement(boundary) && boundary.type).toBe(Suspense);
    expect(boundary.props.fallback).toBeNull();
    expect(boundary.props.children).toEqual(<StartSuggestions locale="kn" />);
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
