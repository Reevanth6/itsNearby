import { describe, expect, it, vi } from "vitest";
import { loadPage, openExternal } from "./navigate";

// ST-042 (design §4): the dialer or maps link replaces the page (jsdom follows only a hash).
describe("leaving for another app", () => {
  it("navigates the page to the link", () => {
    openExternal("#dialed");

    expect(window.location.hash).toBe("#dialed");
  });
});

// ST-097d: after a sign-in the page is loaded anew, in the history entry it should have.
describe("loading a page of the site", () => {
  const here = () => ({
    href: "https://site.example/en/search?q=fan#top",
    pathname: "/en/search",
    search: "?q=fan",
    reload: vi.fn(),
    replace: vi.fn(),
    assign: vi.fn(),
  });

  it.each([
    ["/en/search?q=fan", "reload", []],
    ["/en/search?q=fan&action=call", "replace", ["/en/search?q=fan&action=call"]],
    ["/en/b/ravi?action=call", "assign", ["/en/b/ravi?action=call"]],
  ] as const)("%s: %s", (path, how, args) => {
    const location = here();

    loadPage(path, location);

    expect(location[how]).toHaveBeenCalledExactlyOnceWith(...args);
    const calls = [location.reload, location.replace, location.assign].flatMap((f) => f.mock.calls);
    expect(calls).toHaveLength(1);
  });
});
