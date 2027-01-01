import { render } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "./brand";
import { usePageTitle, useTabTitle } from "./use-page-title";

// The page's own title in the tab (WCAG 2.4.2; UX §26 U19 for the provider's pages), also when
// Next's comes in after it (BUG-073).

function Titled({ title }: { title: string }) {
  useTabTitle(title);
  return null;
}

function Failed() {
  usePageTitle("Something went wrong");
  return null;
}

const LAYOUTS_TITLE = `${BRAND_NAME} for businesses`;
const PAGES_TITLE = `Overview – Meera – ${BRAND_NAME}`;

const titleElement = () => document.head.querySelector("title");

/** As Next does on a move inside the console: the old `<title>` out, one with the layout's in. */
function nextPutsItsTitle(title = LAYOUTS_TITLE) {
  titleElement()?.remove();
  const element = document.createElement("title");
  element.textContent = title;
  document.head.prepend(element);
}

/** Lets a watcher of the page have its say. */
const afterWatchers = () => new Promise((resolve) => setTimeout(resolve));

describe("useTabTitle", () => {
  beforeEach(() => nextPutsItsTitle());

  it("sets the page's title, follows a change, and puts the old one back", () => {
    const { rerender, unmount } = render(<Titled title={PAGES_TITLE} />);
    expect(document.title).toBe(PAGES_TITLE);
    rerender(<Titled title={`Business profile – Meera – ${BRAND_NAME}`} />);
    expect(document.title).toBe(`Business profile – Meera – ${BRAND_NAME}`);
    unmount();
    expect(document.title).toBe(LAYOUTS_TITLE);
  });

  it("BUG-073: keeps the page's title when Next puts the layout's in after it", async () => {
    const { unmount } = render(<Titled title={PAGES_TITLE} />);
    nextPutsItsTitle();
    await vi.waitFor(() => expect(document.title).toBe(PAGES_TITLE));
    nextPutsItsTitle("The layout's newer title");
    await vi.waitFor(() => expect(document.title).toBe(PAGES_TITLE));
    unmount();
    expect(document.title).toBe("The layout's newer title");
    nextPutsItsTitle("Another page");
    await afterWatchers();
    expect(document.title).toBe("Another page");
  });

  it("BUG-073: waits for Next's title when the old one is already out", async () => {
    render(<Titled title={PAGES_TITLE} />);
    titleElement()?.remove();
    await afterWatchers();
    expect(titleElement()).toBeNull();
    nextPutsItsTitle();
    await vi.waitFor(() => expect(document.title).toBe(PAGES_TITLE));
  });

  it("leaves a title alone that came in as the page went", () => {
    const { unmount } = render(<Titled title={PAGES_TITLE} />);
    nextPutsItsTitle("Another page");
    unmount();
    expect(document.title).toBe("Another page");
  });

  it("leaves a translation of its title alone, or the two would answer each other", async () => {
    render(<Titled title={PAGES_TITLE} />);
    document.title = "Resumen – Meera";
    document.head.append(document.createElement("style"));
    await afterWatchers();
    expect(document.title).toBe("Resumen – Meera");
  });

  it("BUG-073: an error page keeps its title too", async () => {
    render(<Failed />);
    nextPutsItsTitle();
    await vi.waitFor(() => expect(document.title).toBe(`Something went wrong | ${BRAND_NAME}`));
  });
});
