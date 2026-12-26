import { rentalAvailabilityOf, type RentalAvailability } from "@/lib/rental-availability";
import { stayOf, type Stay } from "@/lib/stay";

/** The papers a rental's shop asks for, in the order the API sends them. */
const RENTAL_PAPERS = ["DRIVING_LICENCE", "ID_PROOF", "ADDRESS_PROOF"] as const;

/** A rental offer's card (ST-112, RENT-06): whether it can be had, and what its shop asks for. */
export type CardRental = {
  availability: RentalAvailability;
  shortest: { count: number; period: string } | null;
  papers: (typeof RENTAL_PAPERS)[number][];
  /** Only a kind of room in a PG or a service apartment (ST-114). */
  stay: Stay | null;
};

/** What it can't read of a rental is left out; its state then reads as not confirmed (INV-06). */
export function cardRentalOf(rental: Record<string, unknown> | null): CardRental | null {
  const availability = rentalAvailabilityOf(rental);
  if (rental === null || availability === null) return null;
  const { minimum, minimumPeriod } = rental;
  const sent: unknown[] = Array.isArray(rental.papers) ? rental.papers : [];
  return {
    availability,
    shortest:
      typeof minimum === "number" && typeof minimumPeriod === "string"
        ? { count: minimum, period: minimumPeriod }
        : null,
    papers: RENTAL_PAPERS.filter((paper) => sent.includes(paper)),
    stay: stayOf(rental.stay),
  };
}
