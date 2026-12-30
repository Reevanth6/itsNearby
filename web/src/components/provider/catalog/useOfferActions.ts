"use client";

import { useEffect, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import type { BusinessKind } from "@/lib/business-kind";
import type { ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import {
  changeOfferStatus,
  confirmOffer,
  deleteOffer,
  PAUSED,
  PUBLISHED,
  readOffer,
  type OfferOutcome,
  type ProviderOffer,
} from "@/lib/offers-api";
import type { RentalChange } from "@/lib/rental-availability";
import { offerNameOf } from "./catalog-text";
import {
  attemptOf,
  availabilityAttemptOf,
  isIndefinite,
  noticeOf,
  readsAgainAfter,
  type Attempt,
  type RowNotice,
  type WritePart,
} from "./catalog-writes";
import type { Said } from "./Titled";
import type { OfferList } from "./useOfferList";
import { useBranchWrites } from "../branch/useBranchWrites";

// A catalog card's writes (ST-053 slice e1; design §38.10, D-E4, D-E10; UX E-UX5; security S-75):
// one at a time across the list (useBranchWrites), each at the version of the row shown. A row is
// replaced by its answer; a replay, a 412 and a refusal read the offer again (404 removes it); a
// publish or pause whose re-read shows the status asked for, and a delete answered 404, are done.
// The list's one status region says what was done; a refusal is said in its row. Focus after each
// write: the row's title when the row stays, its refusal when there is one, else the list's title.

export const CATALOG_TITLE_ID = "catalog-title";
export const titleIdOf = (offerId: string) => `offer-${offerId}-title`;
export const noticeIdOf = (offerId: string) => `offer-${offerId}-notice`;
/** The title alone, which describes each of the row's buttons (UX review 17). */
export const nameIdOf = (offerId: string) => `offer-${offerId}-name`;

const DONE: Readonly<Record<WritePart, ProviderCopyKey>> = {
  price: "wp.catalog.done.price",
  details: "wp.catalog.done.details",
  stock: "wp.catalog.done.stock",
  availability: "wp.catalog.done.availability",
  publish: "wp.catalog.done.publish",
  pause: "wp.catalog.done.pause",
  delete: "wp.catalog.done.delete",
};

const TARGET_STATUS: Partial<Record<WritePart, string>> = { publish: PUBLISHED, pause: PAUSED };

type Answer = { offer: ProviderOffer | null; isReplayed: boolean };
/** The answer, and the row after it: null when gone, undefined when not read again. */
type Settled = { outcome: OfferOutcome<Answer>; latest: ProviderOffer | null | undefined };

function send(attempt: Attempt, guard: CallGuard): Promise<OfferOutcome<Answer>> {
  const asAnswer = <T>(outcome: OfferOutcome<T>, answer: (value: T) => Answer) =>
    outcome.status === "found"
      ? { status: "found" as const, value: answer(outcome.value) }
      : outcome;
  if (attempt.confirm !== null) {
    const { body, key } = attempt.confirm;
    return confirmOffer(attempt.offer, body, key, guard).then((outcome) =>
      asAnswer(outcome, (written) => written),
    );
  }
  if (attempt.part === "delete")
    return deleteOffer(attempt.offer, guard).then((outcome) =>
      asAnswer(outcome, () => ({ offer: null, isReplayed: false })),
    );
  const change = attempt.part === "pause" ? "pause" : "publish";
  return changeOfferStatus(attempt.offer, change, guard).then((outcome) =>
    asAnswer(outcome, (offer) => ({ offer, isReplayed: false })),
  );
}

export type OfferActions = {
  sending: string | null;
  /** The status region's words for the last write done, or for the list (null: nothing). */
  status: Said | null;
  say: (said: Said | null) => void;
  /** S-88: a row's kept attempt for a part goes when what it would send changes. */
  forget: (offerId: string, part: WritePart) => void;
  /**
   * The row's refusal while the row is at the version it was said for; its "Try again" sends the
   * attempt kept with it as it was sent (S-75). A new version read drops both.
   */
  noticeFor: (offer: ProviderOffer) => ShownNotice | null;
  run: (
    part: Exclude<WritePart, "availability">,
    offer: ProviderOffer,
    stockStatus?: string,
  ) => Promise<void>;
  /** What the owner says of a rental (ST-111), sent as every confirmation is. */
  setAvailability: (offer: ProviderOffer, change: RentalChange) => Promise<void>;
};

export type ShownNotice = { notice: RowNotice; retry: () => void };

/**
 * A row's refusal, the version it was said at, and the attempt it answered. Only the notices of an
 * answer that never came (`retry`, `wait`) show Try again, so only theirs is ever sent again.
 */
type KeptNotice = { version: number; notice: RowNotice; attempt: Attempt };

export function useOfferActions(
  list: OfferList,
  locale: Locale,
  /** Whose words say what was done to an offer (DEC-112). */
  kindOf: (offer: ProviderOffer) => BusinessKind = () => "general",
): OfferActions {
  const writes = useBranchWrites();
  const [notices, setNotices] = useState<Record<string, KeptNotice>>({});
  const [status, setStatus] = useState<Said | null>(null);
  const [focus, setFocus] = useState<{ id: string; count: number }>();
  useEffect(() => {
    if (focus !== undefined) document.getElementById(focus.id)?.focus();
  }, [focus]);
  const focusOn = (id: string) => setFocus((last) => ({ id, count: (last?.count ?? 0) + 1 }));
  const noticeOn = (offerId: string, kept: KeptNotice | null) =>
    setNotices((all) => {
      const others = Object.fromEntries(Object.entries(all).filter(([id]) => id !== offerId));
      return kept === null ? others : { ...others, [offerId]: kept };
    });

  const done = (attempt: Attempt, offer: ProviderOffer) => {
    noticeOn(offer.id, null);
    setStatus({
      key: DONE[attempt.part],
      name: offerNameOf(offer, locale),
      kind: kindOf(offer),
    });
  };
  const gone = (offerId: string, words: Said) => {
    list.remove(offerId);
    noticeOn(offerId, null);
    setStatus(words);
    focusOn(CATALOG_TITLE_ID);
  };

  /** Reads the offer again; null when it is gone (and removed), else the row as it is now. */
  const readAgain = async (offerId: string, guard: CallGuard) => {
    const latest = await readOffer(offerId, guard);
    if (latest.status === "not-found") return null;
    if (latest.status !== "found") return undefined;
    list.replace(latest.value);
    return latest.value;
  };

  const settle = async (
    attempt: Attempt,
    shown: ProviderOffer,
    guard: CallGuard,
  ): Promise<Settled> => {
    const outcome = await send(attempt, guard);
    if (outcome.status !== "found" && isIndefinite(outcome)) return { outcome, latest: undefined };
    // Not found: gone, whatever was asked; a delete that is found is gone too.
    const isGone =
      outcome.status === "not-found" || (attempt.part === "delete" && outcome.status === "found");
    if (isGone) return { outcome, latest: null };
    if (outcome.status === "found" && !outcome.value.isReplayed)
      return { outcome, latest: outcome.value.offer };
    const shouldRead = outcome.status === "found" || readsAgainAfter(outcome);
    return { outcome, latest: shouldRead ? await readAgain(shown.id, guard) : undefined };
  };

  const go = async (attempt: Attempt, shown: ProviderOffer) => {
    const settled = await writes.run<Settled>(shown.id, (guard) => {
      setStatus(null);
      return settle(attempt, shown, guard).then((value) => ({ status: "found" as const, value }));
    });
    if (settled === null || settled.status !== "found") return;
    const { outcome, latest } = settled.value;
    if (latest === null)
      return gone(
        shown.id,
        attempt.part === "delete"
          ? { key: DONE.delete, name: offerNameOf(shown, locale) }
          : { key: "wp.catalog.gone" },
      );
    const isAsked = latest !== undefined && latest.status === TARGET_STATUS[attempt.part];
    if (outcome.status === "found" || isAsked) {
      const row = latest ?? shown;
      if (latest !== undefined) list.replace(latest);
      done(attempt, row);
      return focusOn(titleIdOf(shown.id));
    }
    noticeOn(shown.id, {
      version: latest?.version ?? shown.version,
      notice: noticeOf(outcome),
      attempt,
    });
    focusOn(noticeIdOf(shown.id));
  };

  return {
    sending: writes.sending,
    status,
    say: setStatus,
    forget: (offerId, part) => {
      if (notices[offerId]?.attempt.part === part) noticeOn(offerId, null);
    },
    noticeFor: (offer) => {
      const kept = notices[offer.id];
      if (kept === undefined || kept.version !== offer.version) return null;
      // S-75: Try again sends the attempt as it was: its key, its body and its version.
      return { notice: kept.notice, retry: () => void go(kept.attempt, offer) };
    },
    run: (part, offer, stockStatus) => go(attemptOf(part, offer, stockStatus), offer),
    setAvailability: (offer, change) => go(availabilityAttemptOf(offer, change), offer),
  };
}
