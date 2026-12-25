import type { AttributeDefinition, OfferCategory, OfferRules } from "@/lib/offer-category";
import { EMPTY_DRAFT, type OfferDraft } from "./offer-draft";

// The editor's test data (ST-053 slice e2): a stock-tracked product category with an identity
// ENUM and a number, a service category with batches, and a draft that passes every check.

export const FIRST_DAY = "2026-12-21";
export const LAST_DAY = "2027-12-20";

const productRules: OfferRules = {
  allowedPriceTypes: ["FIXED", "STARTING_AT", "HOURLY", "QUOTE"],
  isStockTracked: true,
  areBatchesAllowed: false,
  isDirectoryOnly: false,
  isRestricted: false,
};

export const fabric: AttributeDefinition = {
  key: "fabric",
  kind: "ENUM",
  label: "Fabric",
  unit: null,
  isRequired: true,
  isIdentity: true,
  choices: [
    { value: "COTTON_SILK", label: "Cotton silk" },
    { value: "LINEN", label: null },
  ],
};

export const sweep: AttributeDefinition = {
  key: "sweep",
  kind: "UNIT_NUMBER",
  label: "Sweep",
  unit: "mm",
  isRequired: false,
  isIdentity: false,
  choices: [],
};

export function aCategory(overrides: Partial<OfferCategory> = {}): OfferCategory {
  return {
    id: "category-fans",
    name: "Fans",
    kind: "PRODUCT",
    path: ["Home", "Fans"],
    rules: productRules,
    attributes: [fabric, sweep],
    skipped: 0,
    ...overrides,
  };
}

export function aServiceCategory(overrides: Partial<OfferCategory> = {}): OfferCategory {
  return aCategory({
    id: "category-yoga",
    name: "Yoga classes",
    kind: "SERVICE",
    path: ["Classes", "Yoga classes"],
    rules: { ...productRules, isStockTracked: false, areBatchesAllowed: true },
    attributes: [],
    ...overrides,
  });
}

export function aDraft(overrides: Partial<OfferDraft> = {}): OfferDraft {
  return {
    ...EMPTY_DRAFT,
    name: "Usha ceiling fan",
    priceType: "FIXED",
    amount: "2,499",
    stockStatus: "IN_STOCK",
    attributes: new Map([["fabric", "COTTON_SILK"]]),
    ...overrides,
  };
}

export const context = (category: OfferCategory = aCategory(), isPublish = false) => ({
  category,
  isPublish,
  firstDay: FIRST_DAY,
  lastDay: LAST_DAY,
});

const term = (
  key: string,
  kind: AttributeDefinition["kind"],
  label: string,
  choices: AttributeDefinition["choices"] = [],
): AttributeDefinition => ({
  key,
  kind,
  label,
  unit: null,
  isRequired: false,
  isIdentity: false,
  choices,
});

/** Self-drive rentals as migration 0070 leaves it, in the API's key order (ST-110). */
/** ST-114: a PG's room types, as migration 0074 defines them. */
export function aPgCategory(overrides: Partial<OfferCategory> = {}): OfferCategory {
  const choices = (...values: [string, string][]) =>
    values.map(([value, label]) => ({ value, label }));
  return aCategory({
    id: "category-pg",
    name: "PG, hostels & co-living",
    kind: "SERVICE",
    path: ["PG, hostels & co-living"],
    rules: { ...productRules, allowedPriceTypes: ["FIXED", "STARTING_AT"], isStockTracked: false },
    attributes: [
      term("rental_address_proof", "BOOLEAN", "Address proof"),
      term("rental_bring", "TEXT", "Anything else to bring"),
      term("rental_deposit", "TEXT", "Deposit"),
      term("rental_id_proof", "BOOLEAN", "ID proof"),
      term("rental_min", "NUMBER", "Shortest stay"),
      term(
        "rental_min_period",
        "ENUM",
        "Shortest stay, counted in",
        choices(["DAY", "Days"], ["WEEK", "Weeks"], ["MONTH", "Months"]),
      ),
      term("stay_ac", "BOOLEAN", "AC"),
      term("stay_attached_bathroom", "BOOLEAN", "Attached bathroom"),
      term("stay_food", "BOOLEAN", "Food"),
      {
        ...term(
          "stay_for",
          "ENUM",
          "Who can stay",
          choices(["WOMEN", "Women"], ["MEN", "Men"], ["ANYONE", "Anyone"]),
        ),
        isRequired: true,
      },
      term("stay_housekeeping", "BOOLEAN", "Housekeeping"),
      term("stay_laundry", "BOOLEAN", "Laundry"),
      {
        ...term("stay_sharing", "ENUM", "Sharing", [
          ...choices(["SINGLE", "Single"], ["DOUBLE", "Double"], ["TRIPLE", "Triple"]),
          { value: "FOUR_OR_MORE", label: null },
        ]),
        isRequired: true,
      },
      term("stay_wifi", "BOOLEAN", "Wi-Fi"),
    ],
    ...overrides,
  });
}

export function aRentalCategory(overrides: Partial<OfferCategory> = {}): OfferCategory {
  return aCategory({
    id: "category-rentals",
    name: "Self-drive rentals",
    kind: "SERVICE",
    path: ["Vehicles", "Self-drive rentals"],
    rules: { ...productRules, allowedPriceTypes: ["FIXED", "STARTING_AT"], isStockTracked: false },
    attributes: [
      term("rental_address_proof", "BOOLEAN", "Address proof"),
      term("rental_bring", "TEXT", "Anything else to bring"),
      term("rental_deposit", "TEXT", "Deposit"),
      term("rental_driving_licence", "BOOLEAN", "Driving licence"),
      term("rental_id_proof", "BOOLEAN", "ID proof"),
      term("rental_min", "NUMBER", "Shortest rental"),
      term("rental_min_period", "ENUM", "Shortest rental, counted in", [
        { value: "HOUR", label: "Hours" },
        { value: "DAY", label: "Days" },
        { value: "WEEK", label: "Weeks" },
        { value: "MONTH", label: null },
      ]),
    ],
    ...overrides,
  });
}
