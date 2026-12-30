"use client";

import { useEffect, useRef, useState } from "react";
import type { BusinessKind } from "@/lib/business-kind";
import { readCategoryFacts, type CategoryFacts } from "@/lib/catalog-categories";
import type { Locale } from "@/lib/i18n";

// The catalog's category names (ST-053 slice e1; design §38.10, D-E8): each distinct id of the
// rows and of the business read once in the page's language, for the page's life: at most the
// business's categories and the rows' (a branch holds 1,000 offers at most). The offers name no
// category, and the API keeps a category's visibility and offer-taking to itself until a save, so
// the page asks Taxonomy (public, no session).

export type CategoryLookup = (categoryId: string) => CategoryFacts | null;

/** Whose words an offer has (DEC-112): its category's, or the business's where that isn't read. */
export function offerKindOf(
  categoryName: CategoryLookup,
  offer: { categoryId: string },
  businessKind: BusinessKind,
): BusinessKind {
  const facts = categoryName(offer.categoryId);
  return facts?.status === "found" ? facts.kind : businessKind;
}

export function useCategoryNames(categoryIds: readonly string[], locale: Locale): CategoryLookup {
  const [facts, setFacts] = useState<Record<string, CategoryFacts>>({});
  // Asked already, answered or not: a re-render never asks twice.
  const asked = useRef(new Set<string>());
  const wanted = [...new Set(categoryIds)].sort().join(" ");

  useEffect(() => {
    for (const id of wanted.split(" ")) {
      const key = `${locale}:${id}`;
      if (id === "" || asked.current.has(key)) continue;
      asked.current.add(key);
      void readCategoryFacts(id, locale).then((answer) => {
        // After the page went, React drops the update; nothing else holds the answer.
        setFacts((known) => ({ ...known, [key]: answer }));
      });
    }
  }, [wanted, locale]);

  return (categoryId) => facts[`${locale}:${categoryId}`] ?? null;
}
