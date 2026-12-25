import { format, t, type Locale } from "@/lib/i18n";
import { DUE_BACK, NOT_CONFIRMED, type RentalAvailability } from "@/lib/rental-availability";
import { rentalStateText, rentalTone } from "@/lib/rental-text";
import { confirmedAtText, relativeTime } from "@/lib/result-text";

// Whether a rental can be had now, under its rent (ST-111, RENT-04; DEC-086): in words and a
// colour, with when its owner last said it. What can't be taken as current says to call.

type Props = { locale: Locale; availability: RentalAvailability; now: number };

export function RentalLine({ locale, availability, now }: Props) {
  const { state, confirmedAt } = availability;
  return (
    <p className="rental-line">
      <strong className={`state ${rentalTone(state)}`}>
        {rentalStateText(locale, availability, now)}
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
