"use client";

import { useId, useState } from "react";
import { tpAs } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { OFFER_QUERY_MAX_LENGTH, type OfferFilter } from "@/lib/offers-api";
import { filterChoicesOf, hasFilter, type FilterChoices, type UrlFilter } from "./catalog-filter";
import { codeWords, statusWords, stockWords } from "./catalog-text";
import type { CategoryLookup } from "./useCategoryNames";
import { useBusinessWords } from "../business-words";
import { useProviderLocale } from "../ProviderLocale";

// The catalog list's filters (ST-053 slice e1; UX E-UX15): one form, in a <details> a phone can
// fold, applied by its Search button, never by a change of a select (WCAG 3.2.2). The URL takes
// the selects (E-UX10); the search text stays in the page's state (S-78).

type Props = {
  filter: OfferFilter;
  choices: FilterChoices;
  categoryName: CategoryLookup;
  onApply: (filter: OfferFilter) => void;
};

type Choice = { key: keyof UrlFilter; label: ProviderCopyKey };

const CHOICES: readonly Choice[] = [
  { key: "status", label: "wp.catalog.filter.status" },
  { key: "freshness", label: "wp.catalog.filter.needs" },
  { key: "categoryId", label: "wp.catalog.filter.category" },
  { key: "stockStatus", label: "wp.catalog.filter.stock" },
];

export function CatalogFilters({ filter, choices, categoryName, onApply }: Props) {
  const { locale } = useProviderLocale();
  const { kind } = useBusinessWords();
  const id = useId();
  // A draft until Search: what the list shows is `filter`, and Back to another URL resets it.
  const [draft, setDraft] = useState(filter);
  const filterKey = JSON.stringify(filter);
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setDraft(filter);
  }
  const optionWords = (key: keyof UrlFilter, value: string): string => {
    switch (key) {
      case "status":
        return statusWords(locale, value);
      case "freshness":
        return codeWords(locale, `wp.catalog.needs.${value}`, value, kind);
      case "categoryId": {
        const facts = categoryName(value);
        return facts?.status === "found" ? facts.name : tp(locale, "wp.catalog.category.gone");
      }
      case "stockStatus":
        return stockWords(locale, value);
    }
  };
  return (
    <details className="catalog-filters" open={hasFilter(filter) || undefined}>
      <summary>{tp(locale, "wp.catalog.filters")}</summary>
      <form
        role="search"
        onSubmit={(event) => {
          event.preventDefault();
          const q = draft.q?.trim() ?? "";
          onApply({ ...draft, q: q === "" ? null : q });
        }}
      >
        {CHOICES.map(({ key, label }) => {
          const values = filterChoicesOf(key, choices);
          // A filter with nothing to choose (needs confirming, unmanaged) isn't offered (D-E6).
          if (values.length === 0) return null;
          return (
            <p key={key}>
              <label htmlFor={`${id}-${key}`}>{tp(locale, label)}</label>
              <select
                id={`${id}-${key}`}
                value={draft[key] ?? ""}
                onChange={(event) =>
                  setDraft({
                    ...draft,
                    [key]: event.target.value === "" ? null : event.target.value,
                  })
                }
              >
                <option value="">{tp(locale, "wp.catalog.filter.any")}</option>
                {values.map((value) => (
                  <option key={value} value={value}>
                    {optionWords(key, value)}
                  </option>
                ))}
              </select>
            </p>
          );
        })}
        <p>
          <label htmlFor={`${id}-q`}>{tpAs(locale, kind, "wp.catalog.search")}</label>
          <input
            id={`${id}-q`}
            type="search"
            maxLength={OFFER_QUERY_MAX_LENGTH}
            autoComplete="off"
            value={draft.q ?? ""}
            onChange={(event) => setDraft({ ...draft, q: event.target.value })}
          />
        </p>
        <p>
          <button type="submit">{tp(locale, "wp.catalog.searchGo")}</button>
        </p>
      </form>
    </details>
  );
}
