"use client";

import { useId, useState } from "react";
import { tpAs, type BusinessKind } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { ProviderOffer } from "@/lib/offers-api";
import {
  AVAILABLE,
  dayText,
  DUE_BACK,
  FROM_DATE,
  NOT_CONFIRMED,
  UNAVAILABLE,
  type RentalAvailability,
  type RentalChange,
} from "@/lib/rental-availability";
import { offerNameOf, timeAgo } from "./catalog-text";
import { validityWindowAt } from "./editor/offer-dates";
import { Titled } from "./Titled";
import type { OfferActions } from "./useOfferActions";
import { useProviderLocale } from "../ProviderLocale";

// A rental's availability in the owner's list (ST-111, RENT-03; DEC-086): three buttons, one tap
// each, what customers read now, and one tap to say again that it is still available.

const DAY_MS = 86_400_000;

type Props = {
  offer: ProviderOffer;
  /** A room's words, or a rental's (DEC-112). */
  kind: BusinessKind;
  now: number;
  canSet: boolean;
  actions: OfferActions;
};

export function AvailabilityControl({ offer, kind, now, canSet, actions }: Props) {
  const { locale } = useProviderLocale();
  const [isPicking, setPicking] = useState(offer.availability?.state === FROM_DATE);
  const { availability } = offer;
  if (availability === null) return null;
  const { state } = availability;
  const isSending = actions.sending !== null;
  const seen = seenText(locale, kind, availability, now);
  const note = <span className="catalog-line muted">{seen}</span>;
  if (!canSet) return note;
  const say = (change: RentalChange) => {
    setPicking(change.availability === FROM_DATE);
    void actions.setAvailability(offer, change);
  };
  const choice = (isPressed: boolean, tone: string, label: string, onClick: () => void) => (
    <button
      type="button"
      className={`status-button ${tone}`}
      aria-pressed={isPressed}
      disabled={isSending}
      onClick={onClick}
    >
      {label}
    </button>
  );
  return (
    <fieldset className="availability">
      <legend className="visually-hidden">
        <Titled text={tp(locale, "wp.rental.availabilityOf")} name={offerNameOf(offer, locale)} />
      </legend>
      <div className="status-buttons">
        {choice(state === AVAILABLE && !isPicking, "good", tp(locale, "wp.rental.available"), () =>
          say({ availability: AVAILABLE }),
        )}
        {choice(isPicking, "careful", tp(locale, "wp.rental.fromDate"), () => setPicking(true))}
        {choice(
          state === UNAVAILABLE && !isPicking,
          "plain",
          tp(locale, "wp.rental.unavailable"),
          () => say({ availability: UNAVAILABLE }),
        )}
      </div>
      {isPicking && <FromDate offer={offer} now={now} isSending={isSending} onSave={say} />}
      {state === NOT_CONFIRMED && availability.confirmedAt !== null && !isPicking && (
        <button
          type="button"
          className="primary"
          disabled={isSending}
          onClick={() => say({ availability: AVAILABLE })}
        >
          {tp(locale, "wp.rental.stillAvailable")}
        </button>
      )}
      {note}
    </fieldset>
  );
}

type FromDateProps = {
  offer: ProviderOffer;
  now: number;
  isSending: boolean;
  onSave: (change: RentalChange) => void;
};

/** The day it is back: after today in India, within a year, as the API takes it. */
export function FromDate({ offer, now, isSending, onSave }: FromDateProps) {
  const { locale } = useProviderLocale();
  const id = useId();
  const { firstDay, lastDay } = validityWindowAt(new Date(now + DAY_MS));
  const saved = offer.availability?.state === FROM_DATE ? offer.availability.availableFrom : null;
  const [date, setDate] = useState(saved ?? "");
  const isTaken = date >= firstDay && date <= lastDay;
  return (
    <div className="availability-date">
      <label htmlFor={id}>
        <span aria-hidden="true">{tp(locale, "wp.rental.date")}</span>
        <span className="visually-hidden">
          <Titled text={tp(locale, "wp.rental.dateOf")} name={offerNameOf(offer, locale)} />
        </span>
      </label>
      <input
        id={id}
        type="date"
        value={date}
        min={firstDay}
        max={lastDay}
        disabled={isSending}
        aria-describedby={`${id}-hint`}
        onChange={(event) => setDate(event.target.value)}
      />
      <span id={`${id}-hint`} className="muted">
        {tp(locale, "wp.rental.dateHint")}
      </span>
      <button
        type="button"
        disabled={isSending || !isTaken || date === saved}
        onClick={() => onSave({ availability: FROM_DATE, availableFrom: date })}
      >
        {tp(locale, "wp.rental.saveDate")}
      </button>
    </div>
  );
}

/** What customers read now, and for how long. */
function seenText(
  locale: Locale,
  kind: BusinessKind,
  availability: RentalAvailability,
  now: number,
): string {
  const { availableFrom, currentUntil, confirmedAt } = availability;
  const time = timeAgo(locale, confirmedAt, now);
  const day = availableFrom ?? currentUntil;
  const date = day === null ? "" : dayText(locale, day, now);
  switch (availability.state) {
    case AVAILABLE:
    case NOT_CONFIRMED:
      if (time === null) return tpAs(locale, kind, "wp.rental.seen.never");
      return availability.state === AVAILABLE
        ? tp(locale, "wp.rental.seen.available", { time, date })
        : tp(locale, "wp.rental.seen.notConfirmed", { time });
    case FROM_DATE:
      return tp(locale, "wp.rental.seen.fromDate", { date });
    case UNAVAILABLE:
      return tp(locale, "wp.rental.seen.unavailable");
    case DUE_BACK:
      return tp(locale, "wp.rental.seen.dueBack", { date });
  }
}
