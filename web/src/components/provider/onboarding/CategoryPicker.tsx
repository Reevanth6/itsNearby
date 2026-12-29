"use client";

import { useId, useMemo, useState } from "react";
import { FieldError } from "@/components/FieldError";
import { MAX_CATEGORY_QUERY_LENGTH } from "@/lib/api";
import { tp } from "@/lib/copy-provider";
import { useProviderLocale } from "../ProviderLocale";
import { useCategories } from "../use-categories";

// The business's categories (ST-053 slice f; design §27.2 step 2, §28.3 U46; PROV-07, API-20.6):
// a search within the published categories, the main one as a radio and up to 5 more as
// checkboxes, with a count. What is chosen stays listed whatever is searched next. "Proposed new
// category" has no API, so the hint says to choose the closest (Q5). A kind of business we can't
// list yet (ST-064) is found all the same, with the reason in place of its controls: left out, the
// person would search again or choose a wrong one.

export type ChosenCategory = { id: string; name: string };

/** PROV-07: a main category and up to 5 more. */
export const MAX_MORE_CATEGORIES = 5;

type Props = {
  primary: ChosenCategory | null;
  more: readonly ChosenCategory[];
  error: string | null;
  /** The main category, with the others less it: one change, so neither overwrites the other. */
  onPrimary: (next: ChosenCategory, more: ChosenCategory[]) => void;
  onMore: (next: ChosenCategory[]) => void;
};

export function CategoryPicker({ primary, more, error, onPrimary, onMore }: Props) {
  const { locale } = useProviderLocale();
  const id = useId();
  const [query, setQuery] = useState("");
  // The words searched (none: the root categories); each Search is a new read, even of the same.
  const [search, setSearch] = useState({ text: "" });
  const filter = useMemo(() => (search.text === "" ? {} : { q: search.text }), [search]);
  const { found, retry } = useCategories(locale, filter);

  const find = () => setSearch({ text: query.trim() });

  const foundNow = found?.status === "found" ? found.value : [];
  // U53: a chosen category the search finds again is named in the page's language now; one it
  // doesn't find keeps the name it was chosen by (API-20.6 reads by words, not by id).
  const named = (item: ChosenCategory): ChosenCategory => ({
    id: item.id,
    name: foundNow.find((category) => category.id === item.id)?.name ?? item.name,
  });
  const chosen = [
    ...(primary === null ? [] : [primary]),
    ...more.filter((item) => item.id !== primary?.id),
  ].map(named);
  const chosenIds = new Set(chosen.map((item) => item.id));
  const results = foundNow.filter(
    (item) => !chosenIds.has(item.id) && item.isClosedToBusinesses !== true,
  );
  const closed = foundNow.filter(
    (item) => !chosenIds.has(item.id) && item.isClosedToBusinesses === true,
  );
  const rows = [...chosen, ...results.map((item) => ({ id: item.id, name: item.name }))];
  const isMoreFull = more.length >= MAX_MORE_CATEGORIES;

  const toggleMore = (category: ChosenCategory, isOn: boolean) =>
    onMore(isOn ? [...more, category] : more.filter((item) => item.id !== category.id));

  return (
    <fieldset aria-describedby={`${id}-hint`}>
      <legend>{tp(locale, "wp.onb.basics.categories")}</legend>
      <p id={`${id}-hint`}>{tp(locale, "wp.onb.categoryHint")}</p>
      <p>
        <label htmlFor={`${id}-search`}>{tp(locale, "wp.onb.basics.categorySearch")}</label>
        <input
          id={`${id}-search`}
          type="search"
          value={query}
          maxLength={MAX_CATEGORY_QUERY_LENGTH}
          // A missing main category is fixed by searching, so the refusal focuses the search (U51).
          aria-invalid={error !== null}
          aria-describedby={error === null ? undefined : `${id}-error`}
          onChange={(event) => setQuery(event.target.value)}
          onKeyDown={(event) => {
            // Enter searches here instead of sending the whole step.
            if (event.key === "Enter") {
              event.preventDefault();
              find();
            }
          }}
        />
        <button type="button" onClick={find}>
          {tp(locale, "wp.onb.basics.categoryFind")}
        </button>
      </p>
      <p role="status">
        {tp(locale, "wp.onb.basics.more")}:{" "}
        {tp(locale, "wp.onb.basics.moreCount", { count: more.length, max: MAX_MORE_CATEGORIES })}
      </p>
      <FieldError id={`${id}-error`}>{error}</FieldError>
      {/* U53: what each column's control means; each control's own name says it too. */}
      {rows.length > 0 && (
        <p aria-hidden="true" className="provider-category-columns">
          <span>{tp(locale, "wp.onb.basics.primary")}</span>
          <span>{tp(locale, "wp.onb.basics.also")}</span>
        </p>
      )}
      <ul>
        {rows.map((category) => (
          <li key={category.id}>
            <label>
              <input
                type="radio"
                name={`${id}-primary`}
                aria-label={tp(locale, "wp.onb.basics.primaryLabel", { category: category.name })}
                checked={primary?.id === category.id}
                onChange={() =>
                  onPrimary(
                    category,
                    more.filter((item) => item.id !== category.id),
                  )
                }
              />
              {category.name}
            </label>{" "}
            <label>
              <input
                type="checkbox"
                aria-label={tp(locale, "wp.onb.basics.alsoLabel", { category: category.name })}
                checked={more.some((item) => item.id === category.id)}
                disabled={
                  primary?.id === category.id ||
                  (isMoreFull && !more.some((item) => item.id === category.id))
                }
                onChange={(event) => toggleMore(category, event.target.checked)}
              />
              {tp(locale, "wp.onb.basics.also")}
            </label>
          </li>
        ))}
      </ul>
      {/* Always here, so that a screen reader hears what a search put in it. */}
      <div role="status">
        {closed.length > 0 && (
          <>
            <ul>
              {closed.map((category) => (
                <li key={category.id}>
                  {category.name}: {tp(locale, "wp.category.closed")}
                </li>
              ))}
            </ul>
            <p>{tp(locale, "wp.category.closedNote")}</p>
          </>
        )}
      </div>
      {found === null && <div aria-busy="true" className="provider-skeleton" />}
      {found?.status === "found" && found.value.length === 0 && (
        <p>{tp(locale, "wp.onb.basics.noCategory")}</p>
      )}
      {found !== null && found.status !== "found" && (
        <div role="alert">
          <p>{tp(locale, "wp.onb.basics.categoriesFailed")}</p>
          <button type="button" onClick={retry}>
            {tp(locale, "wp.common.retry")}
          </button>
        </div>
      )}
    </fieldset>
  );
}
