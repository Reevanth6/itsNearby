"use client";

import { createContext, useContext, useEffect, useState } from "react";
import { getCategory } from "@/lib/api";
import { businessKindOf, categoryKindOf, type BusinessKind } from "@/lib/business-kind";
import type { ProviderBusiness } from "@/lib/provider-api";

// Whose words a business's pages speak (BUG-054, DEC-112), by its categories: the shell reads them
// once for all its pages. Until they are read, or when they can't be, the pages have the general
// words, which are true of every business.

export type BusinessWords = {
  /** What everything the business does is. */
  kind: BusinessKind;
  /**
   * Whether it is a place to stay, by its first category (ST-114), as the API decides it: its
   * branches say what customers see of the address, not how they reach a shop.
   */
  isStay: boolean;
};

export const GENERAL_WORDS: BusinessWords = { kind: "general", isStay: false };

export const BusinessWordsContext = createContext<BusinessWords>(GENERAL_WORDS);

export const useBusinessWords = (): BusinessWords => useContext(BusinessWordsContext);

type Categories = Pick<ProviderBusiness, "primaryCategoryId" | "categoryIds">;

/**
 * The words of this business, the general ones until its categories are read. An answer for other
 * categories is dropped. A page that reads a category again asks the browser, which keeps the
 * Taxonomy's answers (`Cache-Control: public`).
 */
export function useReadWords(business: Categories | null): BusinessWords {
  const ids =
    business === null ? [] : [...new Set([business.primaryCategoryId, ...business.categoryIds])];
  const key = ids.join(",");
  const [read, setRead] = useState<{ key: string; words: BusinessWords }>();
  useEffect(() => {
    if (key === "") return;
    let isCurrent = true;
    void Promise.all(key.split(",").map(readKind)).then((kinds) => {
      const words = { kind: businessKindOf(kinds), isStay: kinds[0] === "stay" };
      if (isCurrent) setRead({ key, words });
    });
    return () => {
      isCurrent = false;
    };
  }, [key]);
  return read?.key === key ? read.words : GENERAL_WORDS;
}

async function readKind(categoryId: string): Promise<BusinessKind> {
  try {
    const read = await getCategory(categoryId, "en");
    return read.status === "found" ? categoryKindOf(read.value) : "general";
  } catch {
    // An answer of another shape is one that couldn't be read (CS-15).
    return "general";
  }
}
