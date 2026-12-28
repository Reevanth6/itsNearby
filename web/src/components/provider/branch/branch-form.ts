import type { FieldProblem } from "@/lib/auth";
import {
  HYBRID,
  STOREFRONT,
  type AddressQuestion,
  type BranchRefusal,
  type PrivateAddressInput,
  type ProviderBranch,
} from "@/lib/branches-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { FieldProblems } from "@/lib/field-problems";
import type { Locale } from "@/lib/i18n";

// The branch forms' values and checks (ST-053 slice c1; design §33.3). The API checks every field
// again (01 §4.4, `BranchFieldRules`); these say what is wrong under the field before anything is
// sent, as the API's 400 names no field.

export const MIN_NAME_LENGTH = 2;
export const MAX_NAME_LENGTH = 120;
export const MAX_LINE_LENGTH = 120;
/** 01 §4.4 (provisional): Bengaluru's pincodes, as the API's `BengaluruPincode`. */
const BENGALURU_PINCODE = /^56[02][0-9]{3}$/;

export type NameValues = { name: string; nameKn: string };

/** An address as typed, with the locality chosen by name; `line2` is the private address's. */
export type AddressValues = {
  line1: string;
  line2: string;
  landmark: string;
  pincode: string;
  locality: { id: string; name: string } | null;
};

export type AddressField = "line1" | "line2" | "landmark" | "pincode" | "locality";

/** A shop's address, which customers see, or a service-area provider's own, which they don't. */
export type AddressKind = "shop" | "private";

// Line 1's message asks for it in its label's words (BUG-050).
const NO_LINE_1: Readonly<Record<AddressKind, ProviderCopyKey>> = {
  shop: "wp.branch.error.line1",
  private: "wp.branch.error.privateLine1",
};

export type Problems = FieldProblems;

/** Whether a branch has a shop customers see (storefront or both), so a public location. */
export function hasPublicPoint(locationType: string): boolean {
  return locationType === STOREFRONT || locationType === HYBRID;
}

export function nameValuesOf(branch: Pick<ProviderBranch, "name" | "nameKn">): NameValues {
  return { name: branch.name, nameKn: branch.nameKn ?? "" };
}

/** A shop's address from its saved text (line 1 holds it all), or a private address's lines. */
export function addressValuesOf(branch: ProviderBranch, locale: Locale): AddressValues {
  const locality =
    branch.locality === undefined || branch.locality === null
      ? null
      : { id: branch.locality.id, name: localityName(branch.locality, locale) };
  const saved = branch.privateAddress;
  if (saved !== null) {
    const { line1, line2, landmark, pincode } = saved;
    return { line1, line2: line2 ?? "", landmark: landmark ?? "", pincode, locality };
  }
  const line1 = branch.publicLocation?.addressText ?? "";
  return { line1, line2: "", landmark: "", pincode: branch.pincode ?? "", locality };
}

function localityName(locality: { name: string; nameKn: string | null }, locale: Locale): string {
  return locale === "kn" && locality.nameKn !== null ? locality.nameKn : locality.name;
}

export const EMPTY_ADDRESS: AddressValues = {
  line1: "",
  line2: "",
  landmark: "",
  pincode: "",
  locality: null,
};

export function nameProblems(values: NameValues, locale: Locale): Problems {
  const problems: Problems = {};
  const length = values.name.trim().length;
  if (length < MIN_NAME_LENGTH || length > MAX_NAME_LENGTH) {
    problems.name = tp(locale, "wp.error.nameLength", { max: MAX_NAME_LENGTH });
  }
  if (values.nameKn.trim().length > MAX_NAME_LENGTH) {
    problems.nameKn = tp(locale, "wp.error.tooLong", { max: MAX_NAME_LENGTH });
  }
  return problems;
}

export function addressProblems(
  values: AddressValues,
  kind: AddressKind,
  locale: Locale,
): Problems {
  const problems: Problems = {};
  if (values.line1.trim() === "") problems.line1 = tp(locale, NO_LINE_1[kind]);
  for (const field of ["line1", "line2", "landmark"] as const) {
    if (values[field].trim().length > MAX_LINE_LENGTH) {
      problems[field] = tp(locale, "wp.error.tooLong", { max: MAX_LINE_LENGTH });
    }
  }
  if (!BENGALURU_PINCODE.test(values.pincode.trim())) {
    problems.pincode = tp(locale, "wp.error.pincode");
  }
  if (values.locality === null) problems.locality = tp(locale, "wp.branch.chooseLocality");
  return problems;
}

/** API-40.6a's text for a shop, as the API joins it (`AddressLookupQuery.AddressText`). */
export function addressTextOf(values: AddressValues): string {
  const landmark = values.landmark.trim();
  const line1 = values.line1.trim();
  return landmark === "" ? line1 : `${line1}, ${landmark}`;
}

/** The shop's address to look up; only once `addressProblems` found none. */
export function questionOf(values: AddressValues): AddressQuestion {
  const landmark = values.landmark.trim();
  return {
    line1: values.line1.trim(),
    landmark: landmark === "" ? null : landmark,
    localityId: (values.locality as { id: string }).id,
    pincode: values.pincode.trim(),
  };
}

/** What a look-up was asked about: a confirmation holds only while the address is the same. */
export function lookupKeyOf(values: AddressValues): string {
  const { line1, landmark, pincode } = values;
  return JSON.stringify([line1.trim(), landmark.trim(), pincode.trim(), values.locality?.id]);
}

/** A service-area provider's address, with no point (S-58). */
export function privateAddressOf(values: AddressValues): PrivateAddressInput {
  const blankToNull = (text: string) => (text.trim() === "" ? null : text.trim());
  return {
    line1: values.line1.trim(),
    line2: blankToNull(values.line2),
    landmark: blankToNull(values.landmark),
    pincode: values.pincode.trim(),
  };
}

// The API's field names, as the forms name them.
const SERVER_FIELDS: Readonly<Record<string, string>> = {
  name: "name",
  nameKn: "nameKn",
  "publicLocation.addressText": "line1",
};

/** The API's field errors (a contact detail in a name or address, §20 U6) under their fields. */
export function serverProblems(fields: readonly FieldProblem[], locale: Locale): Problems {
  const problems: Problems = {};
  for (const problem of fields) {
    const field = SERVER_FIELDS[problem.field] ?? problem.field;
    problems[field] = tp(locale, serverProblemKey(problem));
  }
  return problems;
}

function serverProblemKey({ field, code }: FieldProblem): ProviderCopyKey {
  if (code === "contact_details_not_allowed") return "wp.error.contactDetails";
  // Of a name or an address: a line break, or a character that can't be seen.
  if (code === "invalid" && field in SERVER_FIELDS) return "wp.error.hiddenText";
  return "wp.error.invalid";
}

// 01 §4.4, §33.3: the location and service-area refusals the API names by code. A missing
// boundary's message names the locality in English only, so the line here names none (§35).
const REFUSAL_LINES: Readonly<Record<string, ProviderCopyKey>> = {
  location_accuracy_too_low: "wp.branch.gpsTooFar",
  coverage_outside_service_region: "wp.branch.outsideRegion",
  locality_boundary_missing: "wp.area.boundaryMissing",
  branch_limit_reached: "wp.branch.limitReached",
};

/** What a refused location save or look-up says; null for the refusals said elsewhere. */
export function locationRefusalLine(refusal: BranchRefusal, locale: Locale): string | null {
  switch (refusal.status) {
    case "refused": {
      const key = REFUSAL_LINES[refusal.code];
      return key === undefined ? null : tp(locale, key);
    }
    case "rate-limited":
      // The branch writes' only 429 is the day's address checks (01 §4.4, §33.8 M4).
      return tp(locale, "wp.branch.lookupLimit");
    case "lookup-down":
      return tp(locale, "wp.branch.lookupDown");
    default:
      return null;
  }
}

/** Whether a field's typed value is at its saved one, so the section has nothing to save. */
export function isSameAddress(first: AddressValues, second: AddressValues): boolean {
  return (
    first.line1 === second.line1 &&
    first.line2 === second.line2 &&
    first.landmark === second.landmark &&
    first.pincode === second.pincode &&
    first.locality?.id === second.locality?.id
  );
}
