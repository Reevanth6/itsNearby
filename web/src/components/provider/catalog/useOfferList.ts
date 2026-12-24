"use client";

import { useEffect, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  readOffers,
  type OfferFilter,
  type OfferRefusal,
  type ProviderOffer,
} from "@/lib/offers-api";
import { useCallGuard } from "../use-call-guard";

// A branch's offers as the catalog list shows them (ST-053 slice e1; design §38.10, D-E10, D-E11,
// D-E18): the first page for the filter, "Show more" by the cursor, rows replaced or removed by an
// answer. A re-read (after a 412, on focus) reads as many pages as are shown, so the list keeps
// its place, and shows the last answer until the new one comes. Another filter starts again and
// drops a read on its way: every read takes a ticket, and only the latest one's answer is kept.

/** The rows by an index of ids (D-E18), the next page's cursor, and how many pages are shown. */
type Shown = {
  key: string;
  ids: string[];
  byId: Record<string, ProviderOffer>;
  nextCursor: string | null;
  pages: number;
};

type More = { key: string; state: "loading" } | { key: string; state: "failed" };

export type OfferRows = { status: "found"; offers: ProviderOffer[] };

export type OfferList = {
  /** null until the first answer for this filter. */
  read: OfferRows | OfferRefusal | null;
  isLoadingMore: boolean;
  /** The last "Show more" failed; the rows shown stay. */
  hasMoreFailed: boolean;
  /** Reads the next page; null when the rows shown end the list. */
  showMore: (() => void) | null;
  reload: () => void;
  replace: (offer: ProviderOffer) => void;
  remove: (offerId: string) => void;
};

type PagesRead = { status: "found"; offers: ProviderOffer[]; nextCursor: string | null };

/** Reads `pages` pages in a row from the first; stops at the last page or a refusal. */
export async function readPages(
  branchId: string,
  filter: OfferFilter,
  pages: number,
  guard: CallGuard,
): Promise<PagesRead | OfferRefusal> {
  const offers: ProviderOffer[] = [];
  let cursor: string | null = null;
  for (let page = 0; page < pages; page += 1) {
    const outcome = await readOffers(branchId, filter, cursor, guard);
    if (outcome.status !== "found") return outcome;
    offers.push(...ownRows(branchId, outcome.value.items));
    cursor = outcome.value.nextCursor;
    if (cursor === null) break;
  }
  return { status: "found", offers, nextCursor: cursor };
}

/** S-81: a row of another branch than the route's is never drawn, whatever the API sent. */
function ownRows(branchId: string, items: ProviderOffer[]): ProviderOffer[] {
  return items.filter((offer) => offer.branchId === branchId);
}

function shownOf(key: string, offers: ProviderOffer[], nextCursor: string | null, pages: number) {
  const byId: Record<string, ProviderOffer> = {};
  const ids: string[] = [];
  for (const offer of offers) {
    // A row that moved between pages while they were read is shown once.
    if (byId[offer.id] === undefined) ids.push(offer.id);
    byId[offer.id] = offer;
  }
  return { key, ids, byId, nextCursor, pages };
}

/** A refusal that means the rows can't be trusted any more replaces them; the rest leave them. */
const replacesRows = (refusal: OfferRefusal) =>
  refusal.status === "not-found" || refusal.status === "signed-out";

export function useOfferList(branchId: string, filter: OfferFilter): OfferList {
  const key = `${branchId}:${JSON.stringify(filter)}`;
  const takeGuard = useCallGuard();
  const [shown, setShown] = useState<Shown>();
  const [refusal, setRefusal] = useState<{ key: string; refusal: OfferRefusal }>();
  const [more, setMore] = useState<More | null>(null);
  const [reloads, setReloads] = useState(0);
  const ticket = useRef(0);
  const current = shown?.key === key ? shown : undefined;
  // What the effect reads without running again for it: the filter's meaning is in the key.
  const latest = useRef({ filter, takeGuard, pages: 1 });
  latest.current = { filter, takeGuard, pages: current?.pages ?? 1 };

  useEffect(() => {
    ticket.current += 1;
    const mine = ticket.current;
    const { filter: asked, takeGuard: guardOf, pages } = latest.current;
    // Show more waits for the rows this read brings (architect hook, d0ec8558).
    setMore({ key, state: "loading" });
    void readPages(branchId, asked, pages, guardOf()).then((outcome) => {
      if (ticket.current !== mine) return;
      setMore(null);
      if (outcome.status !== "found") {
        setRefusal({ key, refusal: outcome });
        return;
      }
      setShown(shownOf(key, outcome.offers, outcome.nextCursor, pages));
      setRefusal(undefined);
    });
  }, [branchId, key, reloads]);

  const showMoreAfter = (rows: Shown, cursor: string) => () => {
    ticket.current += 1;
    const mine = ticket.current;
    setMore({ key, state: "loading" });
    void readOffers(branchId, filter, cursor, takeGuard()).then((outcome) => {
      if (ticket.current !== mine) return;
      if (outcome.status !== "found") {
        setMore({ key, state: "failed" });
        return;
      }
      const items = ownRows(branchId, outcome.value.items);
      const offers = [...rows.ids.map((id) => rows.byId[id]), ...items];
      setShown(shownOf(key, offers, outcome.value.nextCursor, rows.pages + 1));
      setMore(null);
    });
  };
  const change = (update: (rows: Shown) => Shown) =>
    setShown((rows) => (rows?.key === key ? update(rows) : rows));
  const refused = refusal?.key === key ? refusal.refusal : undefined;
  // A "Show more" for the last filter says nothing of this one's.
  const moreState = more?.key === key ? more.state : null;
  const cursor = current?.nextCursor ?? null;

  return {
    read: readOf(current, refused),
    isLoadingMore: moreState === "loading",
    hasMoreFailed: moreState === "failed",
    showMore: current === undefined || cursor === null ? null : showMoreAfter(current, cursor),
    reload: () => setReloads((count) => count + 1),
    // Only the ids are shown: an offer the list no longer holds stays out of it.
    replace: (offer) => change((rows) => ({ ...rows, byId: { ...rows.byId, [offer.id]: offer } })),
    remove: (offerId) =>
      change((rows) => ({ ...rows, ids: rows.ids.filter((id) => id !== offerId) })),
  };
}

/** The rows once read; a refusal before any rows, or one that means they can't be trusted. */
function readOf(current: Shown | undefined, refusal: OfferRefusal | undefined): OfferList["read"] {
  if (refusal !== undefined && (current === undefined || replacesRows(refusal))) return refusal;
  if (current === undefined) return null;
  return { status: "found", offers: current.ids.map((id) => current.byId[id]) };
}

/** A read is never blocked or too large; were it, it is a fault like any other. */
export function readRefusalOf(refusal: OfferRefusal) {
  return refusal.status === "blocked" || refusal.status === "too-large"
    ? { status: "unavailable" as const }
    : refusal;
}
