import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { recentSearches } from "@/lib/recent-searches";
import { SearchBox } from "./SearchBox";

// ST-035 (DEC-026, DEC-027 step 1): on the results page the box shows the page's search and
// changes it in place, and its recent searches come and go with the search.

// The real store, watched: the tests count how often it is read.
vi.mock("@/lib/recent-searches", { spy: true });

vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "guest", user: null }),
  getSession: () => ({ status: "guest", user: null }),
  restoreSession: () => Promise.resolve(),
}));

const onSearch = vi.fn<(text: string, queryPlace: string | null) => void>();
const box = (text: string, showRecentSearches = false) => (
  <SearchBox
    locale="en"
    formId="site-search"
    action="/en/search"
    defaultValue={text}
    onSearch={onSearch}
    showRecentSearches={showRecentSearches}
  />
);

async function renderBox(text: string, showRecentSearches = false) {
  const view = render(box(text, showRecentSearches));
  await act(async () => {});
  return view;
}

beforeEach(() => {
  localStorage.clear();
  onSearch.mockReset();
  vi.mocked(recentSearches).mockClear();
});

describe("the search box on the results page", () => {
  it("searches on the page itself, without leaving it, and remembers a guest's words", async () => {
    await renderBox("fan");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "light" } });

    const isFollowedByBrowser = fireEvent.submit(screen.getByRole("search"));

    expect(isFollowedByBrowser).toBe(false);
    expect(onSearch).toHaveBeenCalledExactlyOnceWith("light", null);
    expect((await recentSearches()).map((recent) => recent.text)).toEqual(["light"]);
  });

  it("shows the search the page goes back to, in place of what was typed", async () => {
    const { rerender } = await renderBox("light");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "ligh" } });

    rerender(box("fan"));

    expect(screen.getByRole("combobox")).toHaveValue("fan");
  });

  it("reads the recent searches again when their section returns, not when it goes", async () => {
    // The section goes as a search starts: its going adds no request to that search.
    const { rerender } = await renderBox("", true);
    expect(recentSearches).toHaveBeenCalledTimes(1);

    await act(async () => rerender(box("fan", false)));
    expect(recentSearches).toHaveBeenCalledTimes(1);

    await act(async () => rerender(box("", true)));
    expect(recentSearches).toHaveBeenCalledTimes(2);
  });

  it("keeps what is being typed while the page's search stays the same", async () => {
    const { rerender } = await renderBox("fan");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "fan re" } });

    rerender(box("fan"));

    expect(screen.getByRole("combobox")).toHaveValue("fan re");
  });
});
