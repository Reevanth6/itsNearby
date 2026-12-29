import { describe, expect, it, vi } from "vitest";
import { loadPage, openExternal, openWithoutReferrer } from "./navigate";

// ST-042 (design §4): the dialer or maps link replaces the page (jsdom follows only a hash).
describe("leaving for another app", () => {
  it("navigates the page to the link", () => {
    openExternal("#dialed");

    expect(window.location.hash).toBe("#dialed");
  });
});

// ST-121 (design §8): a business's website doesn't learn which page the visitor came from.
describe("leaving for a business's website", () => {
  it("opens it in this tab, by a link that sends no referrer", () => {
    const pressed: HTMLAnchorElement[] = [];
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      pressed.push(this);
    });

    openWithoutReferrer("https://meera.example.in/shop");

    expect(pressed.map(({ href, rel, target }) => ({ href, rel, target }))).toEqual([
      { href: "https://meera.example.in/shop", rel: "noreferrer", target: "" },
    ]);
    click.mockRestore();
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
