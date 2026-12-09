"use client";

import { useState } from "react";
import { t, type Locale } from "@/lib/i18n";
import {
  clearRecentSearches,
  RECENT_SEARCHES_SHOWN,
  type RecentSearch,
} from "@/lib/recent-searches";
import { localeOfText } from "@/lib/search-suggestions";

type RecentSearchesSectionProps = {
  locale: Locale;
  recents: readonly RecentSearch[];
  onChoose: (text: string) => void;
  onCleared: () => void;
};

/**
 * The home's "Your recent searches" (SCR-MC-03, ENG-02, DEC-020): the newest few, each searching
 * again, and Clear, which clears the account's history when signed in or this device's for a
 * guest. Nothing shows when there are none.
 */
export function RecentSearchesSection({
  locale,
  recents,
  onChoose,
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
      <ul className="choices">
        {recents.slice(0, RECENT_SEARCHES_SHOWN).map((recent) => (
          <li key={`${recent.searchedAt} ${recent.text}`}>
            <button
              type="button"
              lang={localeOfText(recent.text)}
              onClick={() => onChoose(recent.text)}
            >
              {recent.text}
            </button>
          </li>
        ))}
      </ul>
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
