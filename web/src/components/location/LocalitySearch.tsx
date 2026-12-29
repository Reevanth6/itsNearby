"use client";

import { useEffect, useId, useState } from "react";
import { FieldError } from "@/components/FieldError";
import { format, t, type Locale } from "@/lib/i18n";
import { roundedPoint, type Choice, type Locality } from "@/lib/location";
import { MAX_LOCALITY_QUERY_LENGTH, searchLocalities } from "@/lib/location-api";

/** UX `SearchBar` rules: suggestions from 2 characters, 250 ms after the last keystroke. */
const MIN_QUERY_LENGTH = 2;
const DEBOUNCE_MS = 250;

// The ODbL asks for this credit wherever the gazetteer's names show (ST-021, DEC-014).
const OSM_COPYRIGHT_URL = "https://www.openstreetmap.org/copyright";

/** What the last finished search for `query` gave. */
type SearchResult =
  { status: "found"; query: string; localities: Locality[] } | { status: "failed"; query: string };

type LocalitySearchProps = {
  ref: React.Ref<HTMLInputElement>;
  locale: Locale;
  onChoose: (choice: Choice) => void;
  /** What a form says is wrong with the choice (the provider's branch form, ST-053 c1). */
  problem?: string;
};

/**
 * Locality search (LOC-01, API-20.7) as the visitor types; each keystroke cancels the search before
 * it. A failed search says the area can go in the search text instead (SCR-MC-02).
 */
export function LocalitySearch({ ref, locale, onChoose, problem }: LocalitySearchProps) {
  const [query, setQuery] = useState("");
  const [result, setResult] = useState<SearchResult | null>(null);
  const inputId = useId();
  const errorId = `${inputId}-error`;
  const trimmed = query.trim();
  const isSearchable = trimmed.length >= MIN_QUERY_LENGTH;

  useEffect(() => {
    if (!isSearchable) return;
    const controller = new AbortController();
    const timer = setTimeout(() => {
      searchLocalities(trimmed, locale, controller.signal).then(
        (localities) => setResult({ status: "found", query: trimmed, localities }),
        (error: unknown) => {
          if (controller.signal.aborted) return;
          console.warn("Locality search failed", error);
          setResult({ status: "failed", query: trimmed });
        },
      );
    }, DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [trimmed, isSearchable, locale]);

  // Only the answer to what is in the box now: an older one would list the wrong places.
  const current = isSearchable && result?.query === trimmed ? result : null;
  const localities = current?.status === "found" ? current.localities : [];

  return (
    <div className="locality-search">
      <label htmlFor={inputId}>{t(locale, "location.search")}</label>
      <input
        ref={ref}
        id={inputId}
        type="search"
        value={query}
        maxLength={MAX_LOCALITY_QUERY_LENGTH}
        autoComplete="off"
        aria-invalid={problem === undefined ? undefined : true}
        aria-describedby={problem === undefined ? undefined : errorId}
        onChange={(event) => setQuery(event.target.value)}
      />
      {/* At the box, not under the matches: there can be twenty of them (BUG-050). */}
      <FieldError id={errorId}>{problem}</FieldError>
      <p role="status" className={current?.status === "failed" ? "error" : "muted"}>
        {statusText(locale, current)}
      </p>
      {localities.length > 0 && (
        <>
          <ul className="choices">
            {localities.map((locality) => (
              <li key={locality.id}>
                <button type="button" onClick={() => onChoose(localityChoice(locality))}>
                  {locality.name}
                  {/* DEC-014: the area tells same-named localities apart. */}
                  {locality.area !== null && (
                    <>
                      {" · "}
                      <span className="muted">{locality.area}</span>
                    </>
                  )}
                </button>
              </li>
            ))}
          </ul>
          <p className="muted attribution">
            <a href={OSM_COPYRIGHT_URL}>{t(locale, "location.osm")}</a>
          </p>
        </>
      )}
    </div>
  );
}

function statusText(locale: Locale, result: SearchResult | null): string {
  if (result === null) return "";
  if (result.status === "failed") return t(locale, "location.searchFailed");
  const key = result.localities.length > 0 ? "location.matching" : "location.noMatch";
  return format(t(locale, key), { q: result.query });
}

function localityChoice(locality: Locality): Choice {
  return {
    source: "LOCALITY",
    point: roundedPoint(locality.centroid),
    localityId: locality.id,
    label: locality.name,
    chosenAt: new Date().toISOString(),
  };
}
