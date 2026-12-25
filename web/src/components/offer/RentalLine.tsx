import { format, t, type Locale } from "@/lib/i18n";
import {
  AVAILABLE,
  dayText,
  DUE_BACK,
  FROM_DATE,
  NOT_CONFIRMED,
  type RentalAvailability,
  type RentalState,
} from "@/lib/rental-availability";
import { confirmedAtText, relativeTime } from "@/lib/result-text";

// Whether a rental can be had now, under its rent (ST-111, RENT-04; DEC-086): in words and a
// colour, with when its owner last said it. What can't be taken as current says to call.

const TONES: Partial<Record<RentalState, string>> = { [AVAILABLE]: "good", [FROM_DATE]: "careful" };

type Props = { locale: Locale; availability: RentalAvailability; now: number };

export function RentalLine({ locale, availability, now }: Props) {
  const { state, availableFrom, confirmedAt } = availability;
  const date = availableFrom === null ? "" : dayText(locale, availableFrom, now);
  return (
    <p className="rental-line">
      <strong className={`state ${TONES[state] ?? "plain"}`}>
        {format(t(locale, `offer.availability.${state}`), { date })}
      </strong>
      <span className="muted" title={confirmedAtText(locale, confirmedAt)}>
        {noteOf(locale, availability, now)}
      </span>
    </p>
  );
}

function noteOf(locale: Locale, { state, confirmedAt }: RentalAvailability, now: number): string {
  if (state === DUE_BACK || confirmedAt === null) return t(locale, "offer.availability.call");
  const time = relativeTime(locale, Date.parse(confirmedAt), now);
  return format(
    t(
      locale,
      state === NOT_CONFIRMED ? "offer.availability.lastConfirmed" : "offer.availability.confirmed",
    ),
    { time },
  );
}
