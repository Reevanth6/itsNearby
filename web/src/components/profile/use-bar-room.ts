"use client";

import { useEffect, useRef } from "react";

/** What profile.css leaves under the page for the bar fixed at the bottom of a phone. */
export const BAR_HEIGHT = "--contact-bar-height";

/**
 * Keeps the bar's real height on the page's root while it is shown (ST-066, UX review U-5): it
 * wraps to two or three lines at large text, and must never cover the page's last lines.
 */
export function useBarRoom() {
  const bar = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (bar.current === null) return;
    const root = document.documentElement.style;
    const observer = new ResizeObserver(([entry]) =>
      root.setProperty(BAR_HEIGHT, `${(entry.target as HTMLElement).offsetHeight}px`),
    );
    observer.observe(bar.current);
    return () => {
      observer.disconnect();
      root.removeProperty(BAR_HEIGHT);
    };
  }, []);
  return bar;
}
