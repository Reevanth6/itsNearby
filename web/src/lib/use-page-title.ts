"use client";

import { useEffect } from "react";
import { BRAND_NAME } from "./brand";

const titleElement = () => document.head.querySelector("title");

/**
 * Names the tab while the page is open, and puts the old title back when it goes (WCAG 2.4.2).
 *
 * On each move Next takes the `<title>` out and puts its own in, and on a slow line that comes
 * after the page has named the tab (BUG-073): the page then names that one too. Words written into
 * the element it named are left alone. A browser that translates the page writes there, and the
 * two would answer each other without end.
 */
export function useTabTitle(title: string): void {
  useEffect(() => {
    let previous = document.title;
    document.title = title;
    let named = titleElement();
    const swaps = new MutationObserver(() => {
      const current = titleElement();
      if (!current || current === named) return;
      previous = document.title;
      document.title = title;
      named = current;
    });
    swaps.observe(document.head, { childList: true });
    return () => {
      swaps.disconnect();
      if (titleElement() === named) document.title = previous;
    };
  }, [title]);
}

/** The tab's title for a page Next gives no metadata: a not-found or an error (WCAG 2.4.2). */
export function usePageTitle(title: string): void {
  useTabTitle(`${title} | ${BRAND_NAME}`);
}
