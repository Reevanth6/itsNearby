"use client";

import { useEffect } from "react";
import { getSession, subscribe } from "@/lib/auth";
import { forgetOfferedCategories } from "@/lib/offered-categories";
import { clearSearches } from "@/lib/search-store";

/**
 * Empties what the tab keeps of its searches when the user signs out or another one takes over, in
 * this tab or another (DEC-026). In the layouts, not on the results page: a user can sign out from
 * any page. It runs as the session changes, before any page starts a search for the new asker.
 */
export function ForgetSearches() {
  useEffect(() => {
    let userId = currentUserId();
    return subscribe(() => {
      const previous = userId;
      userId = currentUserId();
      if (previous === null || previous === userId) return;
      clearSearches();
      forgetOfferedCategories();
    });
  }, []);
  return null;
}

function currentUserId(): string | null {
  return getSession().user?.id ?? null;
}
