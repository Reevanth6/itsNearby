"use client";

import { useEffect, useId, useRef, useState } from "react";
import { Icon } from "@/components/Icon";
import { format, t, type Locale } from "@/lib/i18n";
import { priceRangeText } from "@/lib/result-text";
import { writeSearchState, type SearchState } from "@/lib/search-url";
import { FilterForm, type FilterProps } from "./FilterForm";

// The results page's controls (ST-097b, DEC-082; LOC-03, SRCH-08): each change is another search,
// in the URL. On a phone, "Filters" opens a sheet and four quick buttons need one tap; a wide
// window has the same form at the side instead. CSS shows one or the other (globals.css).

/** The filters beside the list, on a wide window. Made anew when the search changes. */
export function FilterSide({ locale, state, onChange }: FilterProps) {
  const titleId = useId();
  return (
    <aside className="filter-side" aria-labelledby={titleId}>
      <h2 id={titleId}>{t(locale, "results.filters")}</h2>
      <FilterForm key={writeSearchState(state)} locale={locale} state={state} onChange={onChange} />
    </aside>
  );
}

/** "Filters", with how many are on, and its sheet: a native modal, so focus stays in it. */
export function FilterButton({ locale, state, onChange }: FilterProps) {
  const [isOpen, setOpen] = useState(false);
  const sheet = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  const count = filtersOnOf(state);

  useEffect(() => {
    if (!isOpen) return;
    // Always rendered, and React sets the ref before any effect runs.
    const dialog = sheet.current as HTMLDialogElement;
    dialog.showModal();
    // The browser gives the focus back to the button when a modal closes.
    return () => dialog.close();
  }, [isOpen]);

  return (
    <>
      <button type="button" className="filter-button" onClick={() => setOpen(true)}>
        <Icon name="filters" />
        {count === 0
          ? t(locale, "results.filters")
          : format(t(locale, "results.filtersOn"), { n: count })}
      </button>
      <dialog
        ref={sheet}
        className="filter-sheet"
        aria-labelledby={titleId}
        onClose={() => setOpen(false)}
      >
        {isOpen && (
          <>
            <div className="filter-sheet-title">
              <h2 id={titleId}>{t(locale, "results.filters")}</h2>
              <button
                type="button"
                aria-label={t(locale, "results.closeFilters")}
                onClick={() => setOpen(false)}
              >
                <Icon name="close" />
              </button>
            </div>
            <FilterForm
              locale={locale}
              state={state}
              onChange={(next) => {
                setOpen(false);
                onChange(next);
              }}
            />
          </>
        )}
      </dialog>
    </>
  );
}

function filtersOnOf(state: SearchState): number {
  const { radiusKm, sort, priceTypes, minPriceInr, maxPriceInr, minRating } = state;
  return [
    radiusKm !== null,
    sort !== "RELEVANCE",
    priceTypes.length > 0,
    minPriceInr !== null || maxPriceInr !== null,
    minRating !== null,
    state.verifiedOnly,
    state.openNow,
  ].filter(Boolean).length;
}

/** The four people reach for first, on a phone; a second tap takes one off. */
export function QuickFilters({ locale, state, onChange }: FilterProps) {
  const sorted = (sort: "DISTANCE" | "PRICE_LOW") => ({
    key: sort,
    isOn: state.sort === sort,
    next: { ...state, sort: state.sort === sort ? ("RELEVANCE" as const) : sort },
  });
  const buttons = [
    { key: "OPEN_NOW", isOn: state.openNow, next: { ...state, openNow: !state.openNow } },
    sorted("DISTANCE"),
    sorted("PRICE_LOW"),
    {
      key: "VERIFIED",
      isOn: state.verifiedOnly,
      next: { ...state, verifiedOnly: !state.verifiedOnly },
    },
  ] as const;
  return (
    <div role="group" aria-label={t(locale, "results.quick")} className="choice-row quick-filters">
      {buttons.map(({ key, isOn, next }) => (
        <button key={key} type="button" aria-pressed={isOn} onClick={() => onChange(next)}>
          {t(locale, `results.quick.${key}`)}
        </button>
      ))}
    </div>
  );
}

type ActiveProps = FilterProps & {
  /** The `categoryId` filter's name; null when the URL has none. */
  categoryName: string | null;
};

/**
 * Each active filter with one tap to remove it (01 §3.5). Open now, Verified and the sort are not
 * here: their quick button, or the form at the side, shows them and takes them off.
 */
export function ActiveFilters({ locale, state, categoryName, onChange }: ActiveProps) {
  const active = activeFiltersOf(locale, state, categoryName);
  if (active.length === 0) return null;
  return (
    <div className="choice-row">
      {active.map(({ text, without }) => (
        <button
          key={text}
          type="button"
          aria-label={format(t(locale, "results.removeFilter"), { filter: text })}
          onClick={() => onChange(without)}
        >
          {text} ×
        </button>
      ))}
    </div>
  );
}

function activeFiltersOf(
  locale: Locale,
  state: SearchState,
  categoryName: string | null,
): { text: string; without: SearchState }[] {
  const priceRange = priceRangeText(locale, state);
  return [
    ...(categoryName === null
      ? []
      : [{ text: categoryName, without: { ...state, categoryId: null } }]),
    ...(state.radiusKm === null
      ? []
      : [
          {
            text: format(t(locale, "results.within"), { km: state.radiusKm }),
            without: { ...state, radiusKm: null },
          },
        ]),
    ...state.priceTypes.map((type) => ({
      text: t(locale, `results.priceType.${type}`),
      without: { ...state, priceTypes: state.priceTypes.filter((other) => other !== type) },
    })),
    ...(priceRange === null
      ? []
      : [{ text: priceRange, without: { ...state, minPriceInr: null, maxPriceInr: null } }]),
    ...(state.minRating === null
      ? []
      : [
          {
            text: format(t(locale, "results.ratingMin"), { n: state.minRating }),
            without: { ...state, minRating: null },
          },
        ]),
  ];
}
