import { isWords, publicOfferOf, type PublicOffer } from "@/lib/public-offers";
import { rentalAvailabilityOf, type RentalAvailability } from "@/lib/rental-availability";
import { FRESHNESS_STATES, type Freshness } from "@/lib/search-answer";
import { isObject } from "@/lib/shape";
import { isSlug } from "@/lib/slug";
import { isUuid } from "@/lib/uuid";

// API-21.3's answer as the offer's page draws it (ST-066 design §4), each field checked (CS-17). An
// answer without a readable offer, branch or category is refused; a batch of another shape is left
// out.

export type OfferBatch = {
  days: string[];
  startTime: string;
  endTime: string;
  ageGroup: string | null;
  level: string | null;
  note: string | null;
};

export type OfferDetail = PublicOffer & {
  categoryId: string;
  /** A product's printed price (owner Q17); never on a quote. */
  mrp: number | null;
  description: string | null;
  descriptionKn: string | null;
  /** By key, as text; the category gives their labels and units. */
  attributes: ReadonlyMap<string, string>;
  batches: OfferBatch[];
  /** When a service's details were confirmed; null for a product. */
  serviceDetails: { confirmedAt: string | null; freshness: Freshness } | null;
  /** Whether a rental can be had (ST-111); null for every other item. */
  availability: RentalAvailability | null;
  branch: {
    id: string;
    slug: string | null;
    name: string;
    localityName: string | null;
    isVerifiedProvider: boolean;
  };
};

const CLOCK = /^([01]\d|2[0-3]):[0-5]\d$/;

export function offerDetailOf(body: unknown): OfferDetail | null {
  const offer = publicOfferOf(body);
  if (offer === null || !isObject(body)) return null;
  const { branch, price } = body;
  if (!isWords(body.categoryId) || !isObject(branch)) return null;
  // Both ids make the page's canonical path, so each is only ever one (S-15).
  if (!isUuid(offer.id) || !isWords(branch.id) || !isUuid(branch.id)) return null;
  if (!isWords(branch.name)) return null;
  const mrp = isObject(price) && offer.price.type !== "QUOTE" ? price.mrp : null;
  return {
    ...offer,
    categoryId: body.categoryId,
    mrp: typeof mrp === "number" && mrp > 0 ? mrp : null,
    description: textOrNull(body.description),
    descriptionKn: textOrNull(body.descriptionKn),
    attributes: attributesOf(body.attributes),
    batches: Array.isArray(body.batches) ? body.batches.flatMap(batchOf) : [],
    serviceDetails: serviceDetailsOf(body.serviceDetails),
    availability: rentalAvailabilityOf(body.availability),
    branch: {
      id: branch.id,
      slug: isSlug(branch.slug) ? branch.slug : null,
      name: branch.name,
      localityName: textOrNull(branch.localityName),
      isVerifiedProvider: branch.isVerifiedProvider === true,
    },
  };
}

function attributesOf(value: unknown): Map<string, string> {
  const attributes = new Map<string, string>();
  if (!isObject(value)) return attributes;
  for (const [key, item] of Object.entries(value))
    if (isWords(item) || typeof item === "number" || typeof item === "boolean")
      attributes.set(key, String(item));
  return attributes;
}

function batchOf(value: unknown): OfferBatch[] {
  if (!isObject(value) || !Array.isArray(value.days) || !value.days.every(isWords)) return [];
  const { days, startTime, endTime } = value;
  if (!isClock(startTime) || !isClock(endTime) || days.length === 0) return [];
  return [
    {
      days,
      startTime,
      endTime,
      ageGroup: textOrNull(value.ageGroup),
      level: textOrNull(value.level),
      note: textOrNull(value.note),
    },
  ];
}

function serviceDetailsOf(value: unknown): OfferDetail["serviceDetails"] {
  if (!isObject(value)) return null;
  const freshness = FRESHNESS_STATES.find((state) => state === value.freshness);
  return freshness === undefined ? null : { confirmedAt: textOrNull(value.confirmedAt), freshness };
}

const isClock = (value: unknown): value is string => typeof value === "string" && CLOCK.test(value);
const textOrNull = (value: unknown) => (isWords(value) ? value : null);
