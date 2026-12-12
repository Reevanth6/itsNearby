"use client";

import Link from "next/link";
import { usePathname, useSearchParams } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { OriginChip } from "@/components/location/LocationChip";
import { useOrigin } from "@/components/location/use-origin";
import { SiteHeader } from "@/components/SiteHeader";
import { useSession } from "@/lib/auth";
import { format, t, type Locale } from "@/lib/i18n";
import { isPersonal, roundedPoint, type Choice, type Origin, type Point } from "@/lib/location";
import { offeredCategoryName, rememberOfferedCategory } from "@/lib/offered-categories";
import { correctSearchUrl, keepSearchOrigin, pushSearch, searchAgain } from "@/lib/results-history";
import { signInHref } from "@/lib/returnTo";
import { isAnotherPlace, planSearch } from "@/lib/search-plan";
import type { DidYouMean } from "@/lib/search-answer";
import type { ResultsView } from "@/lib/search-run";
import type { StoredSearch } from "@/lib/search-store";
import {
  readSearchState,
  withArea,
  withNewQuery,
  withOfferedCategory,
  writeSearchState,
  type SearchState,
} from "@/lib/search-url";
import { ResultList, WidenButton } from "./ResultList";
import { ResultSkeletons } from "./ResultSkeletons";
import { SearchBox } from "./SearchBox";
import { SearchControls } from "./SearchControls";
import { SearchNotices } from "./SearchNotices";
import { SearchProblemNotice } from "./SearchProblemNotice";
import { isSamePoint, useKeptPoint } from "./use-kept-point";
import { useSearchResults } from "./use-search-results";

const SEARCH_FORM_ID = "site-search";

/** UX-ST-01: a first page that takes longer says so, and offers to ask again. */
const SLOW_AFTER_MS = 8_000;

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
  const session = useSession();
  const [searchCount, setSearchCount] = useState(0);
  const keptPoint = useKeptPoint(usePathname(), raw);
  const plan = planSearch({ locale, state, keptPoint, origin: visitor.origin, session });
  const hasSearch = plan.kind !== "nothing";
  useAdoptedOrigin(raw, state, plan.kind === "adoptOrigin" ? plan.point : null);
  const pointToKeep = plan.kind === "keepOrigin" ? plan.point : null;
  useKeptOrigin(raw, pointToKeep?.lat ?? null, pointToKeep?.lon ?? null);
  /** Where the search on screen starts from, when its URL or its history entry says. */
  const searchOrigin = state.origin ?? keptPoint ?? null;
  const results = useSearchResults({ plan: plan.kind === "search" ? plan : null, searchCount });
  const view = plan.kind === "needsArea" ? NEEDS_AREA : results.view;
  const path = query === "" ? "/search" : `/search?${query}`;

  /**
   * Another search, or the same one again: either asks anew and starts at the top. `kept` is the
   * saved place's or the fix's point it starts from, which stays out of its URL (DEC-026 item 7);
   * a search goes on from the one its entry has unless its URL names a place.
   */
  function search(next: SearchState, kept: Point | null = keptPoint ?? null) {
    const nextQuery = writeSearchState(next);
    const nextKept = next.origin === null ? kept : null;
    const isSameSearch = nextQuery === query && isSamePoint(nextKept, keptPoint ?? null);
    if (!isSameSearch) return pushSearch(nextQuery, nextKept);
    searchAgain(nextQuery, nextKept);
    setSearchCount((count) => count + 1);
  }

  /** The search from a place the visitor chose: a named area in the URL, any other kept. */
  function searchFrom(choice: Choice) {
    if (!isPersonal(choice)) return search(withArea(state, choice.point), null);
    search(withoutArea(state), roundedPoint(choice.point));
  }

  /**
   * "Did you mean" a category: another search from the same place (DEC-026 item 12). The page
   * pushes it itself, which the server never hears of, so the offer's name is kept to name it.
   */
  function searchOfferedCategory(offered: DidYouMean) {
    rememberOfferedCategory(locale, offered.id, offered.name);
    search(withOfferedCategory(state, offered.id));
  }

  return (
    <main>
      <SiteHeader locale={locale} path={path} />
      <SearchBox
        locale={locale}
        formId={SEARCH_FORM_ID}
        action={`/${locale}/search`}
        defaultValue={state.q}
        onSearch={(text) => search(withNewQuery(state, text))}
        showRecentSearches={!hasSearch}
      >
        <OriginChip
          locale={locale}
          visitor={visitor}
          isAreaNeeded={view.status === "needsArea"}
          onChosen={(choice) => {
            // With nothing typed, a place left with the entry would still be the next search's.
            if (hasSearch || searchOrigin !== null) searchFrom(choice);
          }}
        />
        {/* Before the recent searches, which follow these: the headings stay in order. */}
        <h1>{headingOf(locale, state, category)}</h1>
        {!hasSearch && <p>{t(locale, "results.nothing")}</p>}
      </SearchBox>
      {!hasSearch && startSuggestions}
      {hasSearch && visitor.origin !== null && isAnotherPlace(searchOrigin, visitor.origin) && (
        <AnotherPlaceNotice
          locale={locale}
          origin={visitor.origin}
          onSearchFrom={(origin) => {
            // An approximate area of their own is neither written nor kept (LOC-01.7).
            if (origin.kind === "CHOSEN") return searchFrom(origin.choice);
            search(withoutArea(state), null);
          }}
        />
      )}
      {hasSearch && (
        <SearchControls
          locale={locale}
          state={state}
          categoryName={
            state.categoryId === null ? null : categoryNameOf(locale, category, state.categoryId)
          }
          onChange={search}
        />
      )}
      {hasSearch && (
        <Results
          locale={locale}
          searchId={`${searchCount}:${query}`}
          view={view}
          signInHref={signInHref(locale, `/${locale}${path}`)}
          onLoadMore={results.loadMore}
          onRetry={results.retry}
          onWiden={(radiusKm) => search({ ...state, radiusKm })}
          categoryHref={(categoryId) =>
            `/${locale}/search?${writeSearchState(withOfferedCategory(state, categoryId))}`
          }
          onSearchCategory={searchOfferedCategory}
        />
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
  Pick<React.ComponentProps<typeof SearchNotices>, "categoryHref" | "onSearchCategory">;

function Results(props: ResultsViewProps) {
  const { locale, searchId, view, onRetry, onWiden, categoryHref, onSearchCategory, ...listProps } =
    props;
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
        categoryHref={categoryHref}
        onSearchCategory={onSearchCategory}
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

/**
 * The search with no place in its URL: from a kept point, or from the visitor's own origin. A
 * radius the visitor chose goes with the place it was chosen for (SRCH-LOC-03.2).
 */
function withoutArea(state: SearchState): SearchState {
  return { ...state, origin: null, radiusKm: null };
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
