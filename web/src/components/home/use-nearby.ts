"use client";

import { useEffect, useState } from "react";
import type { Locale } from "@/lib/i18n";
import type { Point } from "@/lib/location";
import { fetchNearby } from "@/lib/nearby-api";
import type { ResultCard } from "@/lib/search-answer";

export type Nearby =
  /** No place to look from yet, or no answer for it: the home shows nothing. */
  | { status: "none" }
  | { status: "loading" }
  /** `now` is when it came, for what the cards say of today. */
  | { status: "found"; cards: ResultCard[]; now: number };

type Answer = { askedFor: string; cards: ResultCard[] | null; now: number };

/**
 * The businesses near `point`, asked for again when the point changes; the request before it is
 * then dropped, and its answer is never shown for the new place. A failure is only logged: the
 * home works without them.
 */
export function useNearby(locale: Locale, point: Point | null): Nearby {
  const [answer, setAnswer] = useState<Answer | null>(null);
  const lat = point?.lat ?? null;
  const lon = point?.lon ?? null;
  const askedFor = `${locale} ${lat} ${lon}`;

  useEffect(() => {
    if (lat === null || lon === null) return;
    const request = new AbortController();
    fetchNearby({ lat, lon }, locale, request.signal)
      .catch((error: unknown) => {
        if (!request.signal.aborted) console.warn("Nearby businesses request failed", error);
        return null;
      })
      .then((cards) => {
        if (!request.signal.aborted) setAnswer({ askedFor, cards, now: Date.now() });
      });
    return () => request.abort();
  }, [locale, lat, lon, askedFor]);

  if (point === null) return { status: "none" };
  if (answer?.askedFor !== askedFor) return { status: "loading" };
  if (answer.cards === null) return { status: "none" };
  return { status: "found", cards: answer.cards, now: answer.now };
}
