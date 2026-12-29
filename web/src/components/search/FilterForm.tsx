"use client";

import { useId, useState, type FormEvent, type ReactNode } from "react";
import { FieldError } from "@/components/FieldError";
import { format, t, type Locale } from "@/lib/i18n";
import {
  EMPTY_SEARCH,
  MAX_PRICE_INR,
  MIN_RATINGS,
  PRICE_TYPES,
  RADII_KM,
  readSearchState,
  SORTS,
  type SearchState,
} from "@/lib/search-url";

export type FilterProps = {
  locale: Locale;
  state: SearchState;
  /** Another search with these filters: all of them at once, in the URL. */
  onChange: (next: SearchState) => void;
};

/** What the form sets. The category isn't here: it goes with its own chip. */
type Filters = Pick<
  SearchState,
  | "radiusKm"
  | "sort"
  | "priceTypes"
  | "minPriceInr"
  | "maxPriceInr"
  | "minRating"
  | "verifiedOnly"
  | "openNow"
>;
const NO_FILTERS: Filters = {
  radiusKm: EMPTY_SEARCH.radiusKm,
  sort: EMPTY_SEARCH.sort,
  priceTypes: EMPTY_SEARCH.priceTypes,
  minPriceInr: EMPTY_SEARCH.minPriceInr,
  maxPriceInr: EMPTY_SEARCH.maxPriceInr,
  minRating: EMPTY_SEARCH.minRating,
  verifiedOnly: EMPTY_SEARCH.verifiedOnly,
  openNow: EMPTY_SEARCH.openNow,
};

/** Distance, sort and filters (LOC-03, SRCH-08, DEC-082): nothing is searched until "Show results". */
export function FilterForm({ locale, state, onChange }: FilterProps) {
  const [isPriceInvalid, setPriceInvalid] = useState(false);
  const errorId = useId();

  /** The message goes as soon as the prices can be used (BUG-050). */
  function recheck(event: FormEvent<HTMLFormElement>) {
    if (isPriceInvalid) setPriceInvalid(filtersOf(new FormData(event.currentTarget)) === null);
  }

  function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const next = filtersOf(new FormData(event.currentTarget));
    setPriceInvalid(next === null);
    if (next !== null) onChange({ ...state, ...next });
  }

  const choice = (name: string, value: string | number | null, text: string, isOn: boolean) => (
    <label key={text}>
      <input type="radio" name={name} value={value ?? ""} defaultChecked={isOn} />
      {text}
    </label>
  );
  const only = (name: "openNow" | "verifiedOnly", text: string) => (
    <label>
      <input type="checkbox" name={name} value="true" defaultChecked={state[name]} />
      {text}
    </label>
  );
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
    <form className="filter-form" onSubmit={apply} onChange={recheck}>
      <Group title={t(locale, "results.radius")} className="pills">
        {[null, ...RADII_KM].map((radiusKm) =>
          choice(
            "r",
            radiusKm,
            radiusKm === null
              ? t(locale, "results.radiusAuto")
              : format(t(locale, "results.km"), { km: radiusKm }),
            state.radiusKm === radiusKm,
          ),
        )}
      </Group>
      <Group title={t(locale, "results.sort")}>
        {SORTS.map((sort) =>
          choice("sort", sort, t(locale, `results.sort.${sort}`), state.sort === sort),
        )}
      </Group>
      <Group title={t(locale, "results.showOnly")}>
        {only("openNow", t(locale, "results.openNow"))}
        {only("verifiedOnly", t(locale, "results.verifiedOnly"))}
      </Group>
      <Group title={t(locale, "results.price")} className="prices">
        {priceField("minPrice", state.minPriceInr)}
        {priceField("maxPrice", state.maxPriceInr)}
        {isPriceInvalid && (
          <FieldError id={errorId} isAlert>
            {t(locale, "results.priceInvalid")}
          </FieldError>
        )}
      </Group>
      <Group title={t(locale, "results.priceType")}>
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
      </Group>
      <Group title={t(locale, "results.rating")}>
        {[null, ...MIN_RATINGS].map((rating) =>
          choice(
            "minRating",
            rating,
            rating === null
              ? t(locale, "results.ratingAny")
              : format(t(locale, "results.ratingMin"), { n: rating }),
            state.minRating === rating,
          ),
        )}
      </Group>
      <div className="filter-actions">
        <button type="button" onClick={() => onChange({ ...state, ...NO_FILTERS })}>
          {t(locale, "results.clearFilters")}
        </button>
        <button type="submit">{t(locale, "results.applyFilters")}</button>
      </div>
    </form>
  );
}

function Group({
  title,
  className,
  children,
}: {
  title: string;
  className?: string;
  children: ReactNode;
}) {
  return (
    <fieldset className={className}>
      <legend>{title}</legend>
      {children}
    </fieldset>
  );
}

/** The form's filters, read by the URL's own rules; null when a price can't be used. */
function filtersOf(form: FormData): Filters | null {
  const params = new URLSearchParams();
  const set = (name: string, value: string) => {
    if (value !== "") params.set(name, value);
  };
  set("priceType", form.getAll("priceType").join(","));
  for (const name of [
    "r",
    "sort",
    "minPrice",
    "maxPrice",
    "minRating",
    "verifiedOnly",
    "openNow",
  ]) {
    // An unticked checkbox isn't in the form at all.
    set(name, String(form.get(name) ?? "").trim());
  }
  const { state, invalid } = readSearchState(params);
  if (invalid.length > 0) return null;
  const { radiusKm, sort, priceTypes, minPriceInr, maxPriceInr, minRating } = state;
  const { verifiedOnly, openNow } = state;
  return {
    radiusKm,
    sort,
    priceTypes,
    minPriceInr,
    maxPriceInr,
    minRating,
    verifiedOnly,
    openNow,
  };
}
