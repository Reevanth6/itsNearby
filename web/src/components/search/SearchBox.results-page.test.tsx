import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { recentSearches } from "@/lib/recent-searches";
import { SearchBox } from "./SearchBox";

// ST-035 (DEC-026): on the results page the box shows the page's search and changes it in place.

vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "guest", user: null }),
  getSession: () => ({ status: "guest", user: null }),
  restoreSession: () => Promise.resolve(),
}));

const onSearch = vi.fn<(text: string) => void>();
const box = (text: string) => (
  <SearchBox
    locale="en"
    formId="site-search"
    action="/en/search"
    defaultValue={text}
    onSearch={onSearch}
  />
);

async function renderBox(text: string) {
  const view = render(box(text));
  await act(async () => {});
  return view;
}

beforeEach(() => {
  localStorage.clear();
  onSearch.mockReset();
});

describe("the search box on the results page", () => {
  it("searches on the page itself, without leaving it, and remembers a guest's words", async () => {
    await renderBox("fan");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "light" } });

    const isFollowedByBrowser = fireEvent.submit(screen.getByRole("search"));

    expect(isFollowedByBrowser).toBe(false);
    expect(onSearch).toHaveBeenCalledExactlyOnceWith("light");
    expect((await recentSearches()).map((recent) => recent.text)).toEqual(["light"]);
  });

  it("shows the search the page goes back to, in place of what was typed", async () => {
    const { rerender } = await renderBox("light");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "ligh" } });

    rerender(box("fan"));

    expect(screen.getByRole("combobox")).toHaveValue("fan");
  });

  it("keeps what is being typed while the page's search stays the same", async () => {
    const { rerender } = await renderBox("fan");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "fan re" } });

    rerender(box("fan"));

    expect(screen.getByRole("combobox")).toHaveValue("fan re");
  });
});
