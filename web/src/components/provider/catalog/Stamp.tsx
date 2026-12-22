"use client";

import { tp } from "@/lib/copy-provider";
import { t } from "@/lib/i18n";
import type { OfferStamp } from "@/lib/offers-api";
import { freshnessWords } from "./catalog-text";
import { useProviderLocale } from "../ProviderLocale";

// A value's freshness in words, with its time (ST-053 slice e1; design §38.10, E-UX4, E-UX17),
// shared by the list's rows and the edit page's stamped groups (e3a, E3-UX3 a).

type FreshnessProps = {
  stamp: OfferStamp;
  validUntil: string | null;
  now: number;
  /** Stock's own words once stale: customers see "Stock not recently confirmed" instead. */
  isStock?: boolean;
  /** On the edit page: the line focus goes to after "Still correct" (E3-UX3 f). */
  id?: string;
};

export function Freshness({ stamp, validUntil, now, isStock = false, id }: FreshnessProps) {
  const { locale } = useProviderLocale();
  const words = freshnessWords(locale, stamp, validUntil, now);
  const text =
    isStock && stamp.freshness === "STALE"
      ? tp(locale, "wp.catalog.fresh.STALE_STOCK", { label: t(locale, "card.stockStale") })
      : words.text;
  // Only a fresh value is quiet; one to check stands out, in words as well (E-UX4).
  const tone = stamp.freshness === "FRESH" ? "catalog-line muted" : "catalog-line";
  return (
    <span className={tone} id={id} tabIndex={id === undefined ? undefined : -1}>
      {text}
      {words.at !== undefined && ` (${words.at})`}
    </span>
  );
}
