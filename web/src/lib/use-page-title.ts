"use client";

import { useEffect } from "react";
import { BRAND_NAME } from "./brand";

/** The tab's title for a page Next gives no metadata: a not-found or an error (WCAG 2.4.2). */
export function usePageTitle(title: string) {
  useEffect(() => {
    document.title = `${title} | ${BRAND_NAME}`;
  }, [title]);
}
