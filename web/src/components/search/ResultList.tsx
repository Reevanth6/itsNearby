"use client";

import Link from "next/link";
import { useEffect, useRef } from "react";
import { format, t, type Locale } from "@/lib/i18n";
import type { MoreState, SearchRun } from "@/lib/search-run";
import type { StoredSearch } from "@/lib/search-store";
import { RADII_KM, type RadiusKm } from "@/lib/search-url";
import { ResultCard } from "./ResultCard";
import { ResultSkeletons } from "./ResultSkeletons";
import { SearchProblemNotice } from "./SearchProblemNotice";

/** SRCH-X3: the next page is asked for when the visitor is about this many cards from the end. */
const CARDS_BEFORE_END = 5;

/** SRCH-X4: the API's list ends here for a signed-in user, whatever else is within the radius. */
const MAX_LISTED_RESULTS = 1_000;

type ResultListProps = {
  locale: Locale;
  search: StoredSearch;
  more: MoreState;
  signInHref: string;
  onLoadMore: SearchRun["loadMore"];
  onWiden: (radiusKm: RadiusKm) => void;
};

/**
 * The results in their groups, in the order the API sends them, page after page: offers that name
 * what was asked for, then businesses, then what is only related, then shops that may sell it
 * (DEC-117, SRCH-01.1); businesses first when a shop is what was asked for (DEC-110).
 */
export function ResultList({
  locale,
  search,
  more,
  signInHref,
  onLoadMore,
  onWiden,
}: ResultListProps) {
  const { cards } = search;
  const nearEnd = useSeen<HTMLLIElement>(() => onLoadMore("scroll"), search.nextCursor);
  const nearEndKey = cards.at(-CARDS_BEFORE_END)?.key ?? cards[0].key;
  const now = Date.now();
  const hasOnlyPotentialSellers = cards.every((card) => card.kind === "POTENTIAL_SELLER");
  // Each card's 1-based place in the answer's order, counted once (a Call tap sends it, ENG-04).
  const rankedCards = cards.map((card, index) => ({ card, rankPosition: index + 1 }));
  const groups = [...new Set(cards.map((card) => card.group))];

  return (
    <>
      {hasOnlyPotentialSellers && <p role="status">{t(locale, "results.noneConfirmed")}</p>}
      {groups.map((group) => {
        const cardsOfGroup = rankedCards.filter(({ card }) => card.group === group);
        return (
          <section key={group}>
            <h2>{t(locale, `results.group.${group}`)}</h2>
            {group === "MAY_SELL" && <p className="muted">{t(locale, "results.maySellInfo")}</p>}
            <ul className="results">
              {cardsOfGroup.map(({ card, rankPosition }) => (
                <ResultCard
                  key={card.key}
                  ref={card.key === nearEndKey ? nearEnd : undefined}
                  locale={locale}
                  card={card}
                  now={now}
                  rankPosition={rankPosition}
                />
              ))}
            </ul>
          </section>
        );
      })}
      <ListEnd
        locale={locale}
        search={search}
        more={more}
        signInHref={signInHref}
        onLoadMore={onLoadMore}
        onWiden={onWiden}
      />
    </>
  );
}

/** What comes after the last card: more of them, why not, or how to find more. */
function ListEnd({ locale, search, more, signInHref, onLoadMore, onWiden }: ResultListProps) {
  switch (more.status) {
    case "loading":
      return <ResultSkeletons locale={locale} count={2} />;
    case "signInRequired":
      return <Link href={signInHref}>{t(locale, "results.signIn")}</Link>;
    case "ready":
      return search.nextCursor === null ? (
        <RadiusEnd locale={locale} search={search} onWiden={onWiden} />
      ) : (
        <button type="button" className="secondary" onClick={() => onLoadMore("button")}>
          {t(locale, "results.more")}
        </button>
      );
    default:
      return (
        <SearchProblemNotice locale={locale} problem={more} onRetry={() => onLoadMore("button")} />
      );
  }
}

/** The end of what the API lists: everything within the radius, or the first 1,000 of it. */
export function RadiusEnd({
  locale,
  search,
  onWiden,
}: Pick<ResultListProps, "locale" | "search" | "onWiden">) {
  if (search.cards.length >= MAX_LISTED_RESULTS) {
    return <p>{format(t(locale, "results.cap"), { n: MAX_LISTED_RESULTS })}</p>;
  }
  return (
    <>
      <p>{format(t(locale, "results.end"), { km: search.radiusKm })}</p>
      <WidenButton locale={locale} radiusKm={search.radiusKm} onWiden={onWiden} />
    </>
  );
}

type WidenProps = { locale: Locale; radiusKm: number; onWiden: (radiusKm: RadiusKm) => void };

/** SRCH-X3: the next radius of the ladder; nothing at 50 km. */
export function WidenButton({ locale, radiusKm, onWiden }: WidenProps) {
  const wider = RADII_KM.find((candidate) => candidate > radiusKm);
  if (wider === undefined) return null;
  return (
    <button type="button" className="secondary" onClick={() => onWiden(wider)}>
      {format(t(locale, "results.widen"), { km: wider })}
    </button>
  );
}

/**
 * Calls `onSeen` when the element comes into view, once for each `page`. Without an observer (an
 * older browser) the button does the same.
 */
function useSeen<T extends Element>(onSeen: () => void, page: string | null): React.Ref<T> {
  const element = useRef<T>(null);
  const latest = useRef(onSeen);
  useEffect(() => {
    latest.current = onSeen;
  });
  useEffect(() => {
    if (page === null || element.current === null) return;
    if (typeof IntersectionObserver === "undefined") return;
    const observer = new IntersectionObserver((entries) => {
      if (entries.some((entry) => entry.isIntersecting)) latest.current();
    });
    observer.observe(element.current);
    return () => observer.disconnect();
  }, [page]);
  return element;
}
