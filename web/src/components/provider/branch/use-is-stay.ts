"use client";

import { useEffect, useState } from "react";
import { getCategory } from "@/lib/api";
import { isStayCategory } from "@/lib/stay";

/**
 * Whether the business is a place to stay (ST-114), by its first category: its branches are then
 * asked what customers see of the address, not how they reach a shop. False until the category is
 * read, and when it can't be: the words of every business are true of a PG too.
 */
export function useIsStay(categoryId: string): boolean {
  const [stay, setStay] = useState<{ categoryId: string; isStay: boolean }>();
  useEffect(() => {
    let isCurrent = true;
    getCategory(categoryId, "en")
      .then((read) => {
        if (isCurrent && read.status === "found")
          setStay({ categoryId, isStay: isStayCategory(read.value) });
      })
      // An answer of another shape is one that couldn't be read (CS-15).
      .catch(() => undefined);
    return () => {
      isCurrent = false;
    };
  }, [categoryId]);
  return stay?.categoryId === categoryId && stay.isStay;
}
