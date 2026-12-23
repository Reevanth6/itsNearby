"use client";

import { useEffect, useRef, useState } from "react";
import { format, t, type Locale } from "@/lib/i18n";
import { readMoreOffers, type OffersPage, type PublicOffer } from "@/lib/public-offers";
import { OfferCard } from "./OfferCard";

type OfferListProps = {
  locale: Locale;
  branch: { id: string; slug: string | null };
  first: OffersPage;
  /** When the server drew the first page, so the browser's first render says the same. */
  now: number;
};

const BUTTON_WORDS = {
  idle: "offers.showMore",
  loading: "offers.loadingMore",
  failed: "results.retry",
} as const;

type Shown = { offers: readonly PublicOffer[]; nextCursor: string | null; now: number };

/**
 * Every offer of a business, by title (ST-066 design §3): the first page as the server sent it, and
 * the next one on a tap, asked for by the browser. Focus goes to the first card added, and the
 * status line says how many; a page that fails keeps the cards and offers Try again.
 */
export function OfferList({ locale, branch, first, now }: OfferListProps) {
  const [shown, setShown] = useState<Shown>({ ...first, now });
  const [state, setState] = useState<"idle" | "loading" | "failed">("idle");
  const [added, setAdded] = useState<{ focusId: string; count: number } | null>(null);
  const focused = useRef<HTMLHeadingElement>(null);
  const reading = useRef<AbortController | null>(null);

  useEffect(() => () => reading.current?.abort(), []);
  useEffect(() => {
    if (added !== null) focused.current?.focus();
  }, [added]);

  const showMore = async (cursor: string) => {
    if (reading.current !== null) return;
    const attempt = new AbortController();
    reading.current = attempt;
    setState("loading");
    setAdded(null);
    const page = await readMoreOffers(branch.id, locale, cursor, attempt.signal);
    if (attempt.signal.aborted) return;
    reading.current = null;
    if (page === null) return setState("failed");
    // A title changed between two pages can bring an offer again.
    const known = new Set(shown.offers.map((offer) => offer.id));
    const more = page.offers.filter((offer) => !known.has(offer.id));
    setShown({
      offers: [...shown.offers, ...more],
      nextCursor: page.nextCursor,
      now: Date.now(),
    });
    setState("idle");
    // With nothing new and no more to ask for, the button goes: focus stays in the list, which is
    // never empty (the page draws none for a business with nothing listed).
    const last = shown.offers[shown.offers.length - 1];
    if (more.length > 0) setAdded({ focusId: more[0].id, count: more.length });
    else if (page.nextCursor === null) setAdded({ focusId: last.id, count: 0 });
  };

  const { nextCursor } = shown;
  return (
    <>
      <ul className="results" role="list">
        {shown.offers.map((offer) => (
          <OfferCard
            key={offer.id}
            ref={offer.id === added?.focusId ? focused : undefined}
            locale={locale}
            offer={offer}
            branch={branch}
            now={shown.now}
            level={2}
          />
        ))}
      </ul>
      <p role="status" className={state === "failed" ? undefined : "visually-hidden"}>
        {state === "failed" && t(locale, "offers.moreFailed")}
        {state === "loading" && t(locale, "offers.loadingMore")}
        {state === "idle" &&
          added !== null &&
          added.count > 0 &&
          format(t(locale, "a11y.offersAdded"), { count: added.count })}
      </p>
      {nextCursor !== null && (
        <button
          type="button"
          className="offers-more"
          aria-disabled={state === "loading"}
          onClick={() => void showMore(nextCursor)}
        >
          {t(locale, BUTTON_WORDS[state])}
        </button>
      )}
    </>
  );
}
