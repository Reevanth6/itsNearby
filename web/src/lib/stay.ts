import { t, type Locale } from "@/lib/i18n";
import { isObject } from "@/lib/shape";

// A kind of room in a PG, hostel, co-living or service apartment (ST-114; design
// Docs/design/ST-114-pg-listings.md): a rental that also says who can stay and what the rent
// includes. The keys are the Taxonomy's (migration 0074), shared by the owner's form and the
// customer's pages.

export const SHARING = "stay_sharing";
export const GUESTS = "stay_for";
/** The guests whose place is never shown on a map or by its address (DEC-091 item 4). */
export const WOMEN = "WOMEN";

/** What the rent can include, in the order every page lists it: the API's code and the key. */
export const INCLUSIONS = [
  ["FOOD", "stay_food"],
  ["WIFI", "stay_wifi"],
  ["AC", "stay_ac"],
  ["ATTACHED_BATHROOM", "stay_attached_bathroom"],
  ["LAUNDRY", "stay_laundry"],
  ["HOUSEKEEPING", "stay_housekeeping"],
] as const;
export type Inclusion = (typeof INCLUSIONS)[number][0];

const GUEST_KINDS = [WOMEN, "MEN", "ANYONE"] as const;

export type Stay = {
  /** Null where the owner isn't asked: a service apartment. */
  guests: (typeof GUEST_KINDS)[number] | null;
  included: Inclusion[];
};

type WithAttributes = { attributes: readonly { key: string }[] };

/** A category is a stay when it defines whether food is included, as the API decides it. */
export const isStayCategory = (category: WithAttributes): boolean =>
  category.attributes.some(({ key }) => key === "stay_food");

const KEYS: ReadonlySet<string> = new Set([SHARING, GUESTS, ...INCLUSIONS.map(([, key]) => key)]);
export const isStayFact = (key: string): boolean => KEYS.has(key);

/** The answer's `stay`; null for anything else. What it can't read of one is left out. */
export function stayOf(value: unknown): Stay | null {
  if (!isObject(value)) return null;
  const included: unknown[] = Array.isArray(value.included) ? value.included : [];
  return {
    guests: GUEST_KINDS.find((kind) => kind === value.for) ?? null,
    included: INCLUSIONS.map(([code]) => code).filter((code) => included.includes(code)),
  };
}

/** "Women only"; null when nobody said. */
export const guestsText = (locale: Locale, { guests }: Stay): string | null =>
  guests === null ? null : t(locale, `stay.for.${guests}`);

const SHARING_KINDS = ["SINGLE", "DOUBLE", "TRIPLE", "FOUR_OR_MORE"] as const;

/**
 * "Two people share it", as its owner may have named the room anything; null where nobody said, or
 * for a kind this page has no words for.
 */
export function sharingText(locale: Locale, sharing: string | undefined): string | null {
  const kind = SHARING_KINDS.find((known) => known === sharing);
  return kind === undefined ? null : t(locale, `stay.sharing.${kind}`);
}

/** "Food", as an item of a list. */
export const inclusionText = (locale: Locale, inclusion: Inclusion): string =>
  capitalised(t(locale, `stay.${inclusion}`));

/** "Food, Wi-Fi and attached bathroom"; null for nothing. */
export function includedText(locale: Locale, { included }: Stay): string | null {
  if (included.length === 0) return null;
  const list = new Intl.ListFormat(locale === "kn" ? "kn-IN" : "en-IN", { type: "conjunction" });
  return capitalised(list.format(included.map((inclusion) => t(locale, `stay.${inclusion}`))));
}

const capitalised = (text: string) => text.charAt(0).toLocaleUpperCase("en-IN") + text.slice(1);
