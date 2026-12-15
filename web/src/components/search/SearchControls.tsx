"use client";

import { useId, useRef, useState, type FormEvent } from "react";
import { format, t, type Locale } from "@/lib/i18n";
import { priceRangeText } from "@/lib/result-text";
import {
  MAX_PRICE_INR,
  MIN_RATINGS,
  PRICE_TYPES,
  RADII_KM,
  readSearchState,
  SORTS,
  writeSearchState,
  type SearchState,
} from "@/lib/search-url";

type ControlsProps = {
  locale: Locale;
  state: SearchState;
  /** The `categoryId` filter's name; null when the URL has none. */
  categoryName: string | null;
  onChange: (next: SearchState) => void;
};

/**
 * Radius, sort and filters (LOC-03, SRCH-08): each change is another search, in the URL. Open now,
 * live status and in stock only are not offered yet (DEC-026, the design note).
 */
export function SearchControls({ locale, state, categoryName, onChange }: ControlsProps) {
  return (
    <div className="controls">
      <ChoiceRow
        label={t(locale, "results.radius")}
        options={[null, ...RADII_KM].map((radiusKm) => ({
          text:
            radiusKm === null
              ? t(locale, "results.radiusAuto")
              : format(t(locale, "results.km"), { km: radiusKm }),
          isChosen: state.radiusKm === radiusKm,
          onChoose: () => onChange({ ...state, radiusKm }),
        }))}
      />
      <ChoiceRow
        label={t(locale, "results.sort")}
        options={SORTS.map((sort) => ({
          text: t(locale, `results.sort.${sort}`),
          isChosen: state.sort === sort,
          onChoose: () => onChange({ ...state, sort }),
        }))}
      />
      <FilterPanel locale={locale} state={state} onChange={onChange} />
      <ActiveFilters
        locale={locale}
        state={state}
        categoryName={categoryName}
        onChange={onChange}
      />
    </div>
  );
}

type Choice = { text: string; isChosen: boolean; onChoose: () => void };

/** One of a few, as buttons: a list that searches on every arrow key would ask too often. */
function ChoiceRow({ label, options }: { label: string; options: Choice[] }) {
  return (
    <div role="group" aria-label={label} className="choice-row">
      <span aria-hidden="true">{label}</span>
      {options.map(({ text, isChosen, onChoose }) => (
        <button
          key={text}
          type="button"
          aria-pressed={isChosen}
          onClick={() => {
            if (!isChosen) onChoose();
          }}
        >
          {text}
        </button>
      ))}
    </div>
  );
}

type FilterProps = Omit<ControlsProps, "categoryName">;

/** Closes once filters are applied, so the results are in sight, and keeps the focus. */
function FilterPanel({ locale, state, onChange }: FilterProps) {
  const panel = useRef<HTMLDetailsElement>(null);
  const heading = useRef<HTMLElement>(null);

  function applyAndClose(next: SearchState) {
    // Both are on the page: the form that calls this is inside them.
    panel.current!.open = false;
    heading.current!.focus();
    onChange(next);
  }

  return (
    <details ref={panel}>
      <summary ref={heading}>{t(locale, "results.filters")}</summary>
      {/* Made anew when the search changes, so it shows what the URL says, also after Back. */}
      <FilterForm
        key={writeSearchState(state)}
        locale={locale}
        state={state}
        onChange={applyAndClose}
      />
    </details>
  );
}

function FilterForm({ locale, state, onChange }: FilterProps) {
  const [isPriceInvalid, setPriceInvalid] = useState(false);
  const errorId = useId();

  function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const next = filtersOf(new FormData(event.currentTarget));
    setPriceInvalid(next === null);
    if (next !== null) onChange({ ...state, ...next });
  }

  const priceField = (name: "minPrice" | "maxPrice", value: number | null) => (
    <label>
      {t(locale, `results.${name}`)}
      <input
        name={name}
        inputMode="numeric"
        defaultValue={value ?? ""}
        maxLength={String(MAX_PRICE_INR).length}
        aria-invalid={isPriceInvalid}
        aria-describedby={isPriceInvalid ? errorId : undefined}
      />
    </label>
  );

  return (
    <form onSubmit={apply}>
      <fieldset>
        <legend>{t(locale, "results.priceType")}</legend>
        {PRICE_TYPES.map((type) => (
          <label key={type}>
            <input
              type="checkbox"
              name="priceType"
              value={type}
              defaultChecked={state.priceTypes.includes(type)}
            />
            {t(locale, `results.priceType.${type}`)}
          </label>
        ))}
      </fieldset>
      <fieldset>
        <legend>{t(locale, "results.price")}</legend>
        {priceField("minPrice", state.minPriceInr)}
        {priceField("maxPrice", state.maxPriceInr)}
        {isPriceInvalid && (
          <p id={errorId} role="alert" className="error">
            {t(locale, "results.priceInvalid")}
          </p>
        )}
      </fieldset>
      <fieldset>
        <legend>{t(locale, "results.rating")}</legend>
        {[null, ...MIN_RATINGS].map((rating) => (
          <label key={rating}>
            <input
              type="radio"
              name="minRating"
              value={rating ?? ""}
              defaultChecked={state.minRating === rating}
            />
            {rating === null
              ? t(locale, "results.ratingAny")
              : format(t(locale, "results.ratingMin"), { n: rating })}
          </label>
        ))}
      </fieldset>
      <label>
        <input
          type="checkbox"
          name="verifiedOnly"
          value="true"
          defaultChecked={state.verifiedOnly}
        />
        {t(locale, "results.verifiedOnly")}
      </label>
      <button type="submit">{t(locale, "results.applyFilters")}</button>
    </form>
  );
}

type Filters = Pick<
  SearchState,
  "priceTypes" | "minPriceInr" | "maxPriceInr" | "minRating" | "verifiedOnly"
>;

/** The form's filters, read by the URL's own rules; null when a price can't be used. */
function filtersOf(form: FormData): Filters | null {
  const params = new URLSearchParams();
  const set = (name: string, value: string) => {
    if (value !== "") params.set(name, value);
  };
  set("priceType", form.getAll("priceType").join(","));
  for (const name of ["minPrice", "maxPrice", "minRating", "verifiedOnly"]) {
    // An unticked checkbox isn't in the form at all.
    set(name, String(form.get(name) ?? "").trim());
  }
  const { state, invalid } = readSearchState(params);
  const { priceTypes, minPriceInr, maxPriceInr, minRating, verifiedOnly } = state;
  return invalid.length > 0
    ? null
    : { priceTypes, minPriceInr, maxPriceInr, minRating, verifiedOnly };
}

/** Each active filter with one tap to remove it (01 §3.5). */
function ActiveFilters({ locale, state, categoryName, onChange }: ControlsProps) {
  const priceRange = priceRangeText(locale, state);
  const active: { text: string; without: SearchState }[] = [
    ...(categoryName === null
      ? []
      : [{ text: categoryName, without: { ...state, categoryId: null } }]),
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
    ...(state.verifiedOnly
      ? [{ text: t(locale, "results.verifiedOnly"), without: { ...state, verifiedOnly: false } }]
      : []),
  ];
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
