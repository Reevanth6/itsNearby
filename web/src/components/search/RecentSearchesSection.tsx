"use client";

import { useState } from "react";
import { t, type Locale } from "@/lib/i18n";
import {
  clearRecentSearches,
  RECENT_SEARCHES_SHOWN,
  type RecentSearch,
} from "@/lib/recent-searches";
import { RecentSearchList } from "./RecentSearchList";

type RecentSearchesSectionProps = {
  locale: Locale;
  recents: readonly RecentSearch[];
  onChoose: (text: string) => void;
  onRemoved: (removed: RecentSearch) => void;
  onCleared: () => void;
};

/**
 * The home's "Your recent searches" (SCR-MC-03, ENG-02, DEC-020): the newest few, each to search
 * again or to remove, and Clear, which clears the account's history when signed in or this device's
 * for a guest. Nothing shows when there are none.
 */
export function RecentSearchesSection({
  locale,
  recents,
  onChoose,
  onRemoved,
  onCleared,
}: RecentSearchesSectionProps) {
  const [hasClearFailed, setHasClearFailed] = useState(false);
  if (recents.length === 0) return null;

  function clear() {
    clearRecentSearches().then(
      () => {
        setHasClearFailed(false);
        onCleared();
      },
      (error: unknown) => {
        console.warn("Clearing recent searches failed", error);
        setHasClearFailed(true);
      },
    );
  }

  return (
    <section className="recent-searches" aria-labelledby="recent-searches-title">
      <h2 id="recent-searches-title">{t(locale, "search.recent.title")}</h2>
      <RecentSearchList
        locale={locale}
        recents={recents.slice(0, RECENT_SEARCHES_SHOWN)}
        onChoose={onChoose}
        onRemoved={onRemoved}
      />
      <button type="button" className="link" onClick={clear}>
        {t(locale, "search.recent.clear")}
      </button>
      {hasClearFailed && (
        <p role="alert" className="error">
          {t(locale, "search.recent.clearFailed")}
        </p>
      )}
    </section>
  );
}
