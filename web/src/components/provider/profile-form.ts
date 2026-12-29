import type { FieldProblem } from "@/lib/auth";
import { tp } from "@/lib/copy-provider";
import type { FieldProblems } from "@/lib/field-problems";
import type { Locale } from "@/lib/i18n";
import type { BusinessChanges, ClaimDraft, ProviderBusiness } from "@/lib/provider-api";

// What the business profile form edits and sends (ST-053 slice b; design §17.3, §20 U6, §21.4;
// AC-b5, AC-b7). The limits are API-40.3's (`BusinessFieldRules`); the API checks them again.

export type ProfileField = "displayName" | "displayNameKn" | "description" | "website";

export type ProfileValues = Record<ProfileField, string>;

export const PROFILE_FIELDS: readonly ProfileField[] = [
  "displayName",
  "displayNameKn",
  "description",
  "website",
];

/** API-40.3's shortest business name (`BusinessFieldRules`). */
export const MINIMUM_NAME_LENGTH = 2;

/** The description is the long text, the one field with a counter (design §12 SCR-WP-04). */
export const DESCRIPTION_MAXIMUM_LENGTH = 2000;

export const MAXIMUM_LENGTH: Readonly<Record<ProfileField, number | null>> = {
  displayName: 120,
  displayNameKn: 120,
  description: DESCRIPTION_MAXIMUM_LENGTH,
  website: null,
};

/** The counter is announced only near the limit (design §12 SCR-WP-04): within its last 10 %. */
export const ANNOUNCE_FROM_SHARE = 0.9;

/**
 * The form's starting values. A waiting rename shows in the name fields, so the owner edits on
 * from the name they asked for (DEC-055); customers still see the public one.
 */
export function valuesOf(business: ProviderBusiness): ProfileValues {
  const names = business.pendingName ?? business;
  return {
    displayName: names.displayName,
    displayNameKn: names.displayNameKn ?? "",
    description: business.description ?? "",
    website: business.website ?? "",
  };
}

/**
 * The listing's values with what the owner wrote while their claim was checked (DEC-105). Words
 * they wrote none of stay the listing's: they may never have been told that there are any.
 */
export function withDraft(values: ProfileValues, draft: ClaimDraft | null): ProfileValues {
  if (draft === null) return values;
  return {
    ...values,
    displayName: draft.displayName,
    description: draft.description ?? values.description,
    website: draft.website ?? values.website,
  };
}

/** Only what changed: an empty text clears its field, and an unsent one is kept (API-40.4). */
export function changesOf(start: ProfileValues, now: ProfileValues): BusinessChanges {
  const changes: BusinessChanges = {};
  for (const field of PROFILE_FIELDS) {
    if (now[field] !== start[field]) changes[field] = now[field];
  }
  return changes;
}

/** After a save: the stored value of each field sent, and what is typed in the others. */
export function keptEdits(
  typed: ProfileValues,
  saved: ProfileValues,
  sent: BusinessChanges,
): ProfileValues {
  const next = { ...saved };
  for (const field of PROFILE_FIELDS) {
    if (!(field in sent)) next[field] = typed[field];
  }
  return next;
}

/** The names that take a waiting rename back: the public ones (design §21.4 "Withdraw"). */
export function withdrawal(business: ProviderBusiness): BusinessChanges {
  return { displayName: business.displayName, displayNameKn: business.displayNameKn ?? "" };
}

/** Whether the person may change the profile now; the API still decides (02 §8). */
export function canEdit(business: ProviderBusiness): boolean {
  return (
    business.permissions.includes("business.profile.edit") &&
    business.operationalStatus !== "SUSPENDED" &&
    business.operationalStatus !== "PERMANENTLY_CLOSED"
  );
}

/** What `problemsNow` gives by field, as the list that the fields and the summary read. */
export function problemList(problems: FieldProblems): FieldProblem[] {
  return Object.entries(problems).map(([field, code]) => ({ field, code: code! }));
}

export function isProfileField(field: string): field is ProfileField {
  return (PROFILE_FIELDS as readonly string[]).includes(field);
}

/** What the form can tell by itself of a field the API refused, in the API's codes (BUG-050). */
export function profileProblems(values: ProfileValues): FieldProblems {
  const problems: FieldProblems = {};
  for (const field of PROFILE_FIELDS) {
    const max = MAXIMUM_LENGTH[field];
    if (max !== null && values[field].trim().length > max) problems[field] = "too_long";
  }
  if (values.displayName.trim().length < MINIMUM_NAME_LENGTH) problems.displayName = "too_short";
  const website = values.website.trim();
  if (website !== "" && !/^https:\/\//i.test(website)) problems.website = "https_required";
  return problems;
}

/** Of a name or a description, "invalid" means a line break or a character that can't be seen. */
const TYPED_TEXTS: readonly string[] = ["displayName", "displayNameKn", "legalName", "description"];

/**
 * An API field error in the form's words (§20 U6); a code it doesn't know reads "Check this field".
 */
export function problemText(problem: FieldProblem, locale: Locale): string {
  switch (problem.code) {
    case "contact_details_not_allowed":
      return tp(locale, "wp.error.contactDetails");
    case "too_long": {
      const max = isProfileField(problem.field) ? MAXIMUM_LENGTH[problem.field] : null;
      return max === null
        ? tp(locale, "wp.error.invalid")
        : tp(locale, "wp.error.tooLong", { max });
    }
    case "too_short":
      return tp(locale, "wp.error.tooShort", { min: MINIMUM_NAME_LENGTH });
    case "https_required":
      return tp(locale, "wp.error.websiteHttps");
    case "invalid":
      return tp(
        locale,
        TYPED_TEXTS.includes(problem.field) ? "wp.error.hiddenText" : "wp.error.invalid",
      );
    default:
      return tp(locale, "wp.error.invalid");
  }
}
