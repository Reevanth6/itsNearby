"use client";

import Link from "next/link";
import { useState } from "react";
import { tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import {
  NO_FILTER,
  PUBLISHED,
  STALE_AVAILABILITY,
  type OfferFilter,
  type ProviderOffer,
} from "@/lib/offers-api";
import {
  AVAILABLE,
  dayText,
  needsAnswer,
  type RentalAvailability,
  type RentalChange,
} from "@/lib/rental-availability";
import { useBusinessWords } from "../business-words";
import { FromDate } from "../catalog/AvailabilityControl";
import { offerNameOf } from "../catalog/catalog-text";
import { NoticeLine } from "../catalog/OfferNotice";
import { SaidWords, Titled } from "../catalog/Titled";
import { nameIdOf, useOfferActions, type OfferActions } from "../catalog/useOfferActions";
import { useOfferList } from "../catalog/useOfferList";
import { catalogPath, offerEditPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { useBusiness } from "../useProviderBusiness";

// The overview's check of a branch's rentals (ST-111, DEC-086): each published one that customers
// can't read as available, with the answer beside it. They are counted with what else needs
// attention, so a hook reads them and the attention list draws them.

const TO_CHECK: OfferFilter = { ...NO_FILTER, status: PUBLISHED, freshness: STALE_AVAILABILITY };
/** Enough for a day's answers; the list has the rest. */
const CHECKS_SHOWN = 5;

type Rental = { offer: ProviderOffer; availability: RentalAvailability };

export type RentalChecks = {
  rentals: Rental[];
  actions: OfferActions;
  now: number;
  /** The branch whose rentals they are. */
  branchId: string;
};

/** Until they are read, or when they can't be, nothing is said of them. */
export function useRentalChecks(branchId: string): RentalChecks {
  const { locale } = useProviderLocale();
  const list = useOfferList(branchId, TO_CHECK);
  const actions = useOfferActions(list, locale);
  const [now] = useState(() => Date.now());
  const offers = list.read?.status === "found" ? list.read.offers : [];
  // An answered one leaves at once: its row now holds what was just said.
  const rentals = offers.flatMap((offer) =>
    offer.availability !== null && needsAnswer(offer.availability)
      ? [{ offer, availability: offer.availability }]
      : [],
  );
  return { rentals, actions, now, branchId };
}

/** The rows, inside the attention list; `onAnswered` takes focus when a row goes. */
export function RentalCheckRows(props: { checks: RentalChecks; onAnswered: () => void }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const { kind } = useBusinessWords();
  const { rentals, actions, now, branchId } = props.checks;
  const answer = async (offer: ProviderOffer, change: RentalChange) => {
    await actions.setAvailability(offer, change);
    // A refusal keeps its row, and takes the focus back once it is drawn.
    props.onAnswered();
  };
  return (
    <>
      {rentals.slice(0, CHECKS_SHOWN).map((rental) => (
        <RentalCheck
          key={`${rental.offer.id}:${rental.offer.version}`}
          rental={rental}
          now={now}
          actions={actions}
          onAnswer={(change) => void answer(rental.offer, change)}
        />
      ))}
      {rentals.length > CHECKS_SHOWN && (
        <li>
          <Link href={catalogPath(business.id, branchId)}>
            {tpAs(locale, kind, "wp.today.allOffers")}
          </Link>
        </li>
      )}
    </>
  );
}

type CheckProps = {
  rental: Rental;
  now: number;
  actions: OfferActions;
  onAnswer: (change: RentalChange) => void;
};

function RentalCheck({ rental, now, actions, onAnswer }: CheckProps) {
  const { locale } = useProviderLocale();
  const { kind } = useBusinessWords();
  const [isPicking, setPicking] = useState(false);
  const { offer, availability } = rental;
  const { words, yes, date } = questionOf(locale, availability, now);
  const isSending = actions.sending !== null;
  const nameId = nameIdOf(offer.id);
  return (
    <li>
      <Link id={nameId} href={offerEditPath(offer.businessId, offer.branchId, offer.id)}>
        <Titled text={words} name={offerNameOf(offer, locale)} />
      </Link>
      <div className="rental-answers">
        <button
          type="button"
          className="primary"
          disabled={isSending}
          aria-describedby={nameId}
          onClick={() => onAnswer({ availability: AVAILABLE })}
        >
          {yes}
        </button>
        <button
          type="button"
          aria-expanded={isPicking}
          disabled={isSending}
          aria-describedby={nameId}
          onClick={() => setPicking(!isPicking)}
        >
          {date}
        </button>
      </div>
      {isPicking && <FromDate offer={offer} now={now} isSending={isSending} onSave={onAnswer} />}
      <NoticeLine
        offer={offer}
        kind={kind}
        shown={actions.noticeFor(offer)}
        sending={actions.sending}
      />
    </li>
  );
}

/** What is asked of it, and the words of its two answers. */
function questionOf(locale: Locale, availability: RentalAvailability, now: number) {
  const { availableFrom, confirmedAt } = availability;
  const available = tp(locale, "wp.rental.available");
  const fromDate = tp(locale, "wp.rental.fromDate");
  if (availableFrom !== null) {
    const values = { date: dayText(locale, availableFrom, now) };
    return {
      words: tp(locale, "wp.rental.check.dueBack", values),
      yes: available,
      date: tp(locale, "wp.rental.changeDate"),
    };
  }
  return confirmedAt === null
    ? { words: tp(locale, "wp.rental.check.never"), yes: available, date: fromDate }
    : {
        words: tp(locale, "wp.rental.check.still"),
        yes: tp(locale, "wp.rental.stillAvailable"),
        date: fromDate,
      };
}

/** What the last answer did, said once for the whole list. */
export function RentalChecksSaid({ checks }: { checks: RentalChecks }) {
  const { locale } = useProviderLocale();
  const { status } = checks.actions;
  return (
    <p role="status" className="visually-hidden">
      {status !== null && <SaidWords said={status} locale={locale} />}
    </p>
  );
}
