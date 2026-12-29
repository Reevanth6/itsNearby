"use client";

import { useRef, useState } from "react";
import { flushSync } from "react-dom";
import { format, t, type Locale } from "@/lib/i18n";
import { removeRecentSearch, type RecentSearch } from "@/lib/recent-searches";
import { localeOfText } from "@/lib/search-suggestions";

type RecentSearchListProps = {
  locale: Locale;
  recents: readonly RecentSearch[];
  onChoose: (text: string) => void;
  onRemoved: (removed: RecentSearch) => void;
};

/** Each searches again, and its × removes it, from the account or this device (SCR-MC-03). */
export function RecentSearchList({ locale, recents, onChoose, onRemoved }: RecentSearchListProps) {
  const [hasRemoveFailed, setHasRemoveFailed] = useState(false);
  const list = useRef<HTMLUListElement>(null);

  function remove(recent: RecentSearch, index: number) {
    removeRecentSearch(recent).then(
      () => {
        // Drawn at once, so the focus goes on to the one that took its place, or to the last.
        flushSync(() => {
          setHasRemoveFailed(false);
          onRemoved(recent);
        });
        const crosses = list.current?.querySelectorAll<HTMLButtonElement>("button.remove") ?? [];
        crosses[Math.min(index, crosses.length - 1)]?.focus();
      },
      (error: unknown) => {
        console.warn("Removing a recent search failed", error);
        setHasRemoveFailed(true);
      },
    );
  }

  return (
    <>
      <ul ref={list} className="choices">
        {recents.map((recent, index) => (
          <li key={`${recent.searchedAt} ${recent.text}`}>
            <button
              type="button"
              lang={localeOfText(recent.text)}
              onClick={() => onChoose(recent.text)}
            >
              {recent.text}
            </button>
            <button
              type="button"
              className="remove"
              aria-label={format(t(locale, "search.recent.remove"), { text: recent.text })}
              onClick={() => remove(recent, index)}
            >
              <span aria-hidden="true">×</span>
            </button>
          </li>
        ))}
      </ul>
      {hasRemoveFailed && (
        <p role="alert" className="error">
          {t(locale, "search.recent.removeFailed")}
        </p>
      )}
    </>
  );
}
