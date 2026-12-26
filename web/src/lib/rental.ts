// What makes a category a rental, and the names of its offers' terms (ST-110, RENT-02; migration
// 0070): the API's own keys, shared by the owner's form, the customer's page and the QR standee.

export const RENTAL_TERMS = {
  minimum: "rental_min",
  minimumPeriod: "rental_min_period",
  deposit: "rental_deposit",
  drivingLicence: "rental_driving_licence",
  idProof: "rental_id_proof",
  addressProof: "rental_address_proof",
  bring: "rental_bring",
} as const;

/** The papers a provider ticks, in the order both screens list them. */
export const RENTAL_PAPERS = ["drivingLicence", "idProof", "addressProof"] as const;

/** A rent's units (`RentalRules.Periods`); in capitals, the codes of the shortest rental. */
export const RENT_PERIODS = ["hour", "day", "week", "month"] as const;
export type RentPeriod = (typeof RENT_PERIODS)[number];

/** `RentalRules.MaxMinimum`. */
export const MAX_SHORTEST_RENTAL = 999;

export const isRentPeriod = (unit: string): unit is RentPeriod =>
  RENT_PERIODS.some((period) => period === unit);

/** A category is a rental when it defines the shortest rental's period, as the API decides it. */
export const isRentalCategory = (category: { attributes: readonly { key: string }[] }): boolean =>
  category.attributes.some(({ key }) => key === RENTAL_TERMS.minimumPeriod);

type WithPeriods = {
  attributes: readonly { key: string; choices: readonly { value: string }[] }[];
};

/** The periods a category's rent is for: a PG has none by the hour (ST-114). */
export function rentPeriodsOf(category: WithPeriods): RentPeriod[] {
  const codes = category.attributes.flatMap(({ key, choices }) =>
    key === RENTAL_TERMS.minimumPeriod ? choices.map(({ value }) => value) : [],
  );
  return RENT_PERIODS.filter((period) => codes.includes(period.toUpperCase()));
}

const TERM_KEYS: ReadonlySet<string> = new Set(Object.values(RENTAL_TERMS));
export const isRentalTerm = (key: string): boolean => TERM_KEYS.has(key);
