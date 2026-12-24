"use client";

import Link from "next/link";
import { usePathname, useSearchParams } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { OriginChip } from "@/components/location/LocationChip";
import { useOrigin } from "@/components/location/use-origin";
import { SiteHeader } from "@/components/SiteHeader";
import { useSession } from "@/lib/auth";
import { format, t, type Locale } from "@/lib/i18n";
import type { Origin } from "@/lib/location";
import { offeredCategoryName } from "@/lib/offered-categories";
import { correctSearchUrl, keepSearchOrigin } from "@/lib/results-history";
import { leaveResults } from "@/lib/results-return";
import { signInHref } from "@/lib/returnTo";
import { isAnotherPlace, planSearch } from "@/lib/search-plan";
import type { ResultsView } from "@/lib/search-run";
import type { StoredSearch } from "@/lib/search-store";
import {
  readSearchState,
  withNewQuery,
  writeSearchState,
  type SearchState,
} from "@/lib/search-url";
import { ResultList, WidenButton } from "./ResultList";
import { ResultSkeletons } from "./ResultSkeletons";
import { SearchBox } from "./SearchBox";
import { ActiveFilters, FilterButton, FilterSide, QuickFilters } from "./SearchControls";
import { SearchNotices } from "./SearchNotices";
import { SearchProblemNotice } from "./SearchProblemNotice";
import { useKeptPoint } from "./use-kept-point";
import { useSearchActions } from "./use-search-actions";
import { useSearchResults } from "./use-search-results";

const SEARCH_FORM_ID = "site-search";

/** UX-ST-01: a first page that takes longer says so, and offers to ask again. */
const SLOW_AFTER_MS = 8_000;

/** The visitor's origin while it isn't known yet: a search from it asks for an area. */
const NO_ORIGIN: Origin = { kind: "NONE" };

/** The answer on screen applied a place named in the words (SRCH-03.1). */
function isPlaceFromQuery(view: ResultsView): boolean {
  return view.status === "listed" && view.search.placeFromQuery !== null;
}

/** A category browse from nowhere: the area is asked for before the API is (DEC-016). */
const NEEDS_AREA: ResultsView = { status: "needsArea" };

/** The URL's `categoryId` as the server found it: `name` is null when the API couldn't say. */
export type SearchedCategory = { id: string; isKnown: boolean; name: string | null };

type ResultsProps = {
  locale: Locale;
  category: SearchedCategory | null;
  /** What the page offers while nothing is typed: the home page's shortcuts (DEC-027 step 1). */
  startSuggestions: React.ReactNode;
};

/**
 * The results page (SCR-WC-02, DEC-026): the search is the URL, this component runs it and shows
 * it, and every control changes the URL. List only, no map (ADR-13).
 */
export function SearchResults({ locale, category, startSuggestions }: ResultsProps) {
  const { raw, state, query } = useUrlSearch(category);
  const visitor = useOrigin(locale);
  useEffect(() => leaveResults, []);
  const session = useSession();
  const keptPoint = useKeptPoint(usePathname(), raw);
  const plan = planSearch({ locale, state, keptPoint, origin: visitor.origin, session });
  const hasSearch = plan.kind !== "nothing";
  useAdoptedOrigin(raw, state, plan.kind === "adoptOrigin" ? plan.point : null);
  const pointToKeep = plan.kind === "keepOrigin" ? plan.point : null;
  useKeptOrigin(raw, pointToKeep?.lat ?? null, pointToKeep?.lon ?? null);
  /** Where the search on screen starts from, when its URL or its history entry says. */
  const searchOrigin = state.origin ?? keptPoint ?? null;
  const actions = useSearchActions({ locale, state, query, keptPoint });
  const { searchCount, search, searchFrom, searchFromOwn } = actions;
  const results = useSearchResults({ plan: plan.kind === "search" ? plan : null, searchCount });
  const view = plan.kind === "needsArea" ? NEEDS_AREA : results.view;
  // While the words' place is applied, it wins over any other (LOC-01.9): its own line moves it.
  const isAnotherPlaceShown =
    hasSearch &&
    visitor.origin !== null &&
    !isPlaceFromQuery(view) &&
    isAnotherPlace(searchOrigin, visitor.origin);
  const path = query === "" ? "/search" : `/search?${query}`;

  return (
    <main className="results-page">
      <SiteHeader locale={locale} path={path} />
      <SearchBox
        locale={locale}
        formId={SEARCH_FORM_ID}
        action={`/${locale}/search`}
        defaultValue={state.q}
        onSearch={(text) => search(withNewQuery(state, text))}
        showRecentSearches={!hasSearch}
      >
        <div className="search-tools">
          <OriginChip
            locale={locale}
            visitor={visitor}
            isAreaNeeded={view.status === "needsArea"}
            onChosen={(choice) => {
              // With nothing typed, a place left with the entry would still be the next search's.
              if (hasSearch || searchOrigin !== null) searchFrom(choice);
            }}
          />
          {hasSearch && <FilterButton locale={locale} state={state} onChange={search} />}
        </div>
        {/* Before the recent searches, which follow these: the headings stay in order. */}
        <h1>{headingOf(locale, state, category)}</h1>
        {!hasSearch && <p>{t(locale, "results.nothing")}</p>}
      </SearchBox>
      {!hasSearch && startSuggestions}
      {isAnotherPlaceShown && visitor.origin !== null && (
        <AnotherPlaceNotice locale={locale} origin={visitor.origin} onSearchFrom={searchFromOwn} />
      )}
      {hasSearch && (
        <div className="results-layout">
          <FilterSide locale={locale} state={state} onChange={search} />
          <div>
            <QuickFilters locale={locale} state={state} onChange={search} />
            <ActiveFilters
              locale={locale}
              state={state}
              categoryName={
                state.categoryId === null
                  ? null
                  : categoryNameOf(locale, category, state.categoryId)
              }
              onChange={search}
            />
            <Results
              locale={locale}
              searchId={`${searchCount}:${query}`}
              view={view}
              signInHref={signInHref(locale, `/${locale}${path}`)}
              onLoadMore={results.loadMore}
              onRetry={results.retry}
              onWiden={(radiusKm) => search({ ...state, radiusKm })}
              offeredHref={(offered) =>
                `/${locale}/search?${writeSearchState(actions.offeredSearch(offered))}`
              }
              onSearchOffered={actions.searchOffered}
              onSearchWithoutPlace={() =>
                actions.searchWithoutQueryPlace(visitor.origin ?? NO_ORIGIN)
              }
            />
          </div>
        </div>
      )}
    </main>
  );
}

type ResultsViewProps = {
  locale: Locale;
  /** Another for each search asked for, so one search's wait isn't counted as the next one's. */
  searchId: string;
  view: ResultsView;
  onRetry: () => void;
} & Pick<React.ComponentProps<typeof ResultList>, "signInHref" | "onLoadMore" | "onWiden"> &
  Pick<
    React.ComponentProps<typeof SearchNotices>,
    "offeredHref" | "onSearchOffered" | "onSearchWithoutPlace"
  >;

function Results(props: ResultsViewProps) {
  const { locale, searchId, view, onRetry, onWiden, ...rest } = props;
  const { offeredHref, onSearchOffered, onSearchWithoutPlace, ...listProps } = rest;
  if (view.status === "needsArea") return <p role="status">{t(locale, "results.needsArea")}</p>;
  if (view.status === "loading") {
    return <LoadingResults key={searchId} locale={locale} onRetry={onRetry} />;
  }
  if (view.status !== "listed") {
    return <SearchProblemNotice locale={locale} problem={view} onRetry={onRetry} />;
  }
  const { search, more } = view;
  return (
    <>
      <p role="status">{summaryOf(locale, search)}</p>
      <SearchNotices
        locale={locale}
        search={search}
        offeredHref={offeredHref}
        onSearchOffered={onSearchOffered}
        onSearchWithoutPlace={onSearchWithoutPlace}
      />
      {search.cards.length === 0 ? (
        <>
          <p>{t(locale, "results.emptyHelp")}</p>
          <WidenButton locale={locale} radiusKm={search.radiusKm} onWiden={onWiden} />
          <p>
            <Link href={`/${locale}/categories`}>{t(locale, "results.browse")}</Link>
          </p>
        </>
      ) : (
        <ResultList locale={locale} search={search} more={more} onWiden={onWiden} {...listProps} />
      )}
    </>
  );
}

/** The skeleton; after 8 s also why it takes long, and a way to ask again (UX-ST-01). */
function LoadingResults({ locale, onRetry }: { locale: Locale; onRetry: () => void }) {
  const [attempt, setAttempt] = useState(1);
  const [slowAttempt, setSlowAttempt] = useState(0);
  useEffect(() => {
    const timer = setTimeout(() => setSlowAttempt(attempt), SLOW_AFTER_MS);
    return () => clearTimeout(timer);
  }, [attempt]);

  function askAgain() {
    setAttempt(attempt + 1);
    onRetry();
  }

  return (
    <>
      {slowAttempt === attempt && (
        <div role="status" className="notice">
          <p>{t(locale, "results.slow")}</p>
          <button type="button" onClick={askAgain}>
            {t(locale, "results.retry")}
          </button>
        </div>
      )}
      <ResultSkeletons locale={locale} />
    </>
  );
}

type AnotherPlaceProps = {
  locale: Locale;
  /** The visitor's own. */
  origin: Origin;
  onSearchFrom: (origin: Origin) => void;
};

/** The results are the URL's: an old entry, a link from someone else, an area changed since. */
function AnotherPlaceNotice({ locale, origin, onSearchFrom }: AnotherPlaceProps) {
  return (
    <div className="notice">
      <p>{t(locale, "results.anotherPlace")}</p>
      {origin.kind !== "NONE" && (
        <button type="button" onClick={() => onSearchFrom(origin)}>
          {t(locale, "results.searchFromMine")}
        </button>
      )}
    </div>
  );
}

/** `raw` is the URL's query as it is; `query` is how this page writes the same search. */
type UrlSearch = { raw: string; state: SearchState; query: string };

/**
 * The URL's search. What can't be used (an unknown category among it) is left out of the search at
 * once, and taken out of the address bar, so that shows the search that ran.
 */
function useUrlSearch(category: SearchedCategory | null): UrlSearch {
  const raw = useSearchParams().toString();
  const { state, invalid } = useMemo(() => {
    const read = readSearchState(new URLSearchParams(raw));
    const isUnknown = category?.isKnown === false && read.state.categoryId === category.id;
    return isUnknown
      ? { state: { ...read.state, categoryId: null }, invalid: [...read.invalid, "categoryId"] }
      : read;
  }, [raw, category]);
  const query = writeSearchState(state);

  useEffect(() => {
    if (query === raw) return;
    // The names only: a value may be personal.
    if (invalid.length > 0) console.warn("Search parameters left out", invalid.join(", "));
    correctSearchUrl(raw, query);
  }, [query, raw, invalid]);

  return { raw, state, query };
}

/** A search without an origin starts from the visitor's chosen one, which goes into its URL. */
function useAdoptedOrigin(raw: string, state: SearchState, point: SearchState["origin"]): void {
  const adopted = point === null ? null : writeSearchState({ ...state, origin: point });
  useEffect(() => {
    if (adopted !== null) correctSearchUrl(raw, adopted);
  }, [raw, adopted]);
}

/** A saved place's or a fix's point goes with the history entry, which the search then reads. */
function useKeptOrigin(raw: string, lat: number | null, lon: number | null): void {
  useEffect(() => {
    if (lat !== null && lon !== null) keepSearchOrigin(raw, { lat, lon });
  }, [raw, lat, lon]);
}

function headingOf(locale: Locale, state: SearchState, category: SearchedCategory | null): string {
  if (state.q !== "") return format(t(locale, "results.title"), { q: state.q });
  return state.categoryId === null
    ? t(locale, "search.button")
    : categoryNameOf(locale, category, state.categoryId);
}

/**
 * The category's name as the API gave it (UX-I18N-03): the server's for the URL's category, or the
 * offer's for one the page searched itself (DEC-026 item 12); "Category" when neither can say.
 */
function categoryNameOf(
  locale: Locale,
  category: SearchedCategory | null,
  categoryId: string,
): string {
  const name = category?.id === categoryId ? category.name : null;
  return name ?? offeredCategoryName(locale, categoryId) ?? t(locale, "results.category");
}

function summaryOf(locale: Locale, { cards, nextCursor, radiusKm }: StoredSearch): string {
  if (cards.length === 0) return format(t(locale, "results.empty"), { km: radiusKm });
  if (nextCursor !== null) return format(t(locale, "results.countMore"), { n: cards.length });
  return cards.length === 1
    ? t(locale, "results.countOne")
    : format(t(locale, "results.count"), { n: cards.length });
}
