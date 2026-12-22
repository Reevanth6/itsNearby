"use client";

import { useCallback, useEffect, useState } from "react";
import { getCategories, type Category, type CategoryFilter, type Lookup } from "@/lib/api";
import type { Locale } from "@/lib/i18n";

// One API-20.6 list read for a picker (ST-053 slices f and e2; design §27.2, §41.10): the answer
// for the filter asked last, null while it is read, and a retry that reads the same again. Shared
// by onboarding's categories and the offer editor's leaf picker.

export type CategoriesRead = {
  /** null while reading, or when nothing is asked. */
  found: Lookup<Category[]> | null;
  retry: () => void;
};

/** `filter` null reads nothing; a new filter object reads again, so callers keep it stable. */
export function useCategories(locale: Locale, filter: CategoryFilter | null): CategoriesRead {
  const [attempt, setAttempt] = useState(0);
  const [found, setFound] = useState<Lookup<Category[]> | null>(null);

  useEffect(() => {
    let isCurrent = true;
    setFound(null);
    if (filter === null) return;
    void getCategories(locale, filter).then((answer) => {
      // A later filter, another language, a retry or the page gone drops this answer.
      if (isCurrent) setFound(answer);
    });
    return () => {
      isCurrent = false;
    };
  }, [filter, locale, attempt]);

  const retry = useCallback(() => setAttempt((current) => current + 1), []);
  return { found, retry };
}
