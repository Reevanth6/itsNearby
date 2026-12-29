import {
  EMAIL,
  LOCALITIES,
  PHONE,
  POLYGON,
  RADIUS,
  WHATSAPP,
  type AreaInput,
  type ContactInput,
} from "@/lib/branch-settings-api";
import { SERVICE_AREA_ONLY, type ProviderBranch } from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { Choice } from "@/lib/location";
import type { Problems } from "./branch-form";

// A branch's service area and contacts as the forms hold them, and their checks (ST-053 slice c2;
// design §33.3, §33.10 item 6; API-40.8, 40.9). The API checks everything again; its 400s name no
// field, so these say what is wrong under the field before anything is sent.

/** 01 §4.4 (provisional, as `ServiceAreaOptions`): a radius of 1–25 km, 2 for service only. */
export const MIN_RADIUS_KM = 1;
export const MIN_SERVICE_ONLY_RADIUS_KM = 2;
export const MAX_RADIUS_KM = 25;
export const MAX_LOCALITIES = 30;
export const MAX_PHONES = 3;
const MAX_EMAIL_LENGTH = 254;

// The table's checks (03 §2 ck_contact_value), as `BranchContactRules`.
const PHONE_PATTERN = /^(\+91[6-9][0-9]{9}|\+9180[0-9]{8})$/;
const EMAIL_PATTERN = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;
const COUNTRY_CODE = "+91";

/** A chosen locality; a saved one the API couldn't name within its bound has no name (§34). */
export type AreaLocality = { id: string; name: string | null };

export type AreaValues = { radiusKm: string; localities: AreaLocality[] };

/**
 * A search's choice as an area locality: only a locality's choice with its id is one, so any
 * other is null rather than cast (architect review of main's c2 code).
 */
export function areaLocalityOf(choice: Choice): AreaLocality | null {
  if (choice.source !== "LOCALITY" || choice.localityId === null) return null;
  return { id: choice.localityId, name: choice.label };
}

/** The branch's areas as the form starts from; a drawn one is kept only by not saving (M1). */
export function areaValuesOf(branch: Pick<ProviderBranch, "serviceAreas">, locale: Locale) {
  const radius = branch.serviceAreas.find((area) => area.kind === RADIUS);
  const listed = branch.serviceAreas.find((area) => area.kind === LOCALITIES);
  const names = listed?.localities ?? [];
  const localities = (listed?.localityIds ?? []).map((id) => {
    const named = names.find((locality) => locality?.id === id);
    const name = named ? (locale === "kn" ? (named.nameKn ?? named.name) : named.name) : null;
    return { id, name };
  });
  const radiusKm = radius?.radiusKm;
  return { radiusKm: typeof radiusKm === "number" ? String(radiusKm) : "", localities };
}

/** Whether the branch has a drawn area, which any save here replaces (§33.8 M1). */
export function hasDrawnArea(branch: Pick<ProviderBranch, "serviceAreas">): boolean {
  return branch.serviceAreas.some((area) => area.kind === POLYGON);
}

/**
 * Whether the branch already lists localities. Only then does the form show them: none can be added
 * until our localities have their boundaries, as the API refuses each one (BUG-025, DEC-014).
 */
export function hasLocalities(branch: Pick<ProviderBranch, "serviceAreas">): boolean {
  return branch.serviceAreas.some((area) => area.kind === LOCALITIES);
}

export function minRadiusKmOf(locationType: string): number {
  return locationType === SERVICE_AREA_ONLY ? MIN_SERVICE_ONLY_RADIUS_KM : MIN_RADIUS_KM;
}

export function areaProblems(
  values: AreaValues,
  branch: Pick<ProviderBranch, "locationType" | "serviceAreas">,
  locale: Locale,
): Problems {
  const radius = values.radiusKm.trim();
  const min = minRadiusKmOf(branch.locationType);
  if (radius === "" && values.localities.length === 0)
    return {
      radiusKm: hasLocalities(branch)
        ? tp(locale, "wp.area.error.needed")
        : tp(locale, "wp.area.error.radius", { min, max: MAX_RADIUS_KM }),
    };
  const problems: Problems = {};
  const km = Number(radius);
  if (radius !== "" && !(Number.isFinite(km) && km >= min && km <= MAX_RADIUS_KM))
    problems.radiusKm = tp(locale, "wp.area.error.radius", { min, max: MAX_RADIUS_KM });
  if (values.localities.length > MAX_LOCALITIES)
    problems.localities = tp(locale, "wp.area.error.tooMany", { max: MAX_LOCALITIES });
  return problems;
}

/** API-40.8's set: a radius, the localities, or both; one area of each kind. */
export function areasOf(values: AreaValues): AreaInput[] {
  const areas: AreaInput[] = [];
  const radius = values.radiusKm.trim();
  if (radius !== "") areas.push({ kind: RADIUS, radiusKm: Number(radius) });
  if (values.localities.length > 0)
    areas.push({ kind: LOCALITIES, localityIds: values.localities.map((locality) => locality.id) });
  return areas;
}

export function isSameArea(first: AreaValues, second: AreaValues): boolean {
  const ids = (values: AreaValues) => values.localities.map((locality) => locality.id).join(",");
  return first.radiusKm.trim() === second.radiusKm.trim() && ids(first) === ids(second);
}

/**
 * Phones as typed (the ten digits after +91), the primary one and the WhatsApp one by place, and
 * the email with whether customers see it (ST-041 S-5: off unless the owner ticks it).
 */
export type ContactValues = {
  phones: string[];
  primaryPhone: number;
  whatsApp: number | null;
  email: string;
  isEmailPublic: boolean;
};

export function contactValuesOf(branch: Pick<ProviderBranch, "contacts">): ContactValues {
  const saved = branch.contacts.filter((contact) => contact.kind === PHONE);
  const whatsApp = branch.contacts.find((contact) => contact.kind === WHATSAPP);
  const email = branch.contacts.find((contact) => contact.kind === EMAIL);
  const whatsAppAt = saved.findIndex((phone) => phone.value === whatsApp?.value);
  return {
    phones: saved.length === 0 ? [""] : saved.map((phone) => typedPhoneOf(phone.value)),
    primaryPhone: Math.max(
      0,
      saved.findIndex((phone) => phone.isPrimary),
    ),
    whatsApp: whatsAppAt < 0 ? null : whatsAppAt,
    email: email?.value ?? "",
    isEmailPublic: email?.isPublic ?? false,
  };
}

/**
 * A saved WhatsApp number that is none of the saved phones, as typed, else null. API-40.9 refuses
 * such a set, so the form can't keep it as a choice: it says so, as the next save removes it
 * (architect review of main's c2 code).
 */
export function unmatchedWhatsAppOf(branch: Pick<ProviderBranch, "contacts">): string | null {
  const whatsApp = branch.contacts.find((contact) => contact.kind === WHATSAPP);
  const isAPhone = (value: string) =>
    branch.contacts.some((contact) => contact.kind === PHONE && contact.value === value);
  return whatsApp === undefined || isAPhone(whatsApp.value) ? null : typedPhoneOf(whatsApp.value);
}

function typedPhoneOf(value: string): string {
  return value.startsWith(COUNTRY_CODE) ? value.slice(COUNTRY_CODE.length) : value;
}

/**
 * A phone as the API takes it: ten digits get +91; a leading 0 or 91 is the same number. Spaces
 * and dashes are dropped. Null when it is no Indian mobile or Bengaluru landline.
 */
export function phoneNumberOf(typed: string): string | null {
  const digits = typed.replace(/[\s-]/g, "");
  const national = /^(?:\+91|91|0)?([0-9]{10})$/.exec(digits)?.[1];
  const number = national === undefined ? null : `${COUNTRY_CODE}${national}`;
  return number !== null && PHONE_PATTERN.test(number) ? number : null;
}

/** S-59: a changed email address is not public until the owner ticks it again. */
export function withEmail(values: ContactValues, email: string): ContactValues {
  return { ...values, email, isEmailPublic: email === values.email && values.isEmailPublic };
}

/** A phone added at the end, up to three. */
export function withPhoneAdded(values: ContactValues): ContactValues {
  if (values.phones.length >= MAX_PHONES) return values;
  return { ...values, phones: [...values.phones, ""] };
}

/** A phone removed; the primary and WhatsApp choices follow the phones they named. */
export function withoutPhone(values: ContactValues, index: number): ContactValues {
  const phones = values.phones.filter((_, at) => at !== index);
  const follow = (at: number) => (at > index ? at - 1 : at);
  const whatsApp = values.whatsApp === null || values.whatsApp === index ? null : values.whatsApp;
  return {
    ...values,
    phones,
    primaryPhone: values.primaryPhone === index ? 0 : follow(values.primaryPhone),
    whatsApp: whatsApp === null ? null : follow(whatsApp),
  };
}

export const phoneField = (index: number) => `phone${index}`;

export function contactProblems(values: ContactValues, locale: Locale): Problems {
  const problems: Problems = {};
  const numbers = values.phones.map(phoneNumberOf);
  numbers.forEach((number, index) => {
    if (values.phones[index].trim() === "")
      problems[phoneField(index)] = tp(locale, "wp.contacts.error.phoneMissing");
    else if (number === null) problems[phoneField(index)] = tp(locale, "wp.contacts.error.phone");
    else if (numbers.indexOf(number) < index)
      problems[phoneField(index)] = tp(locale, "wp.contacts.error.phoneTwice");
  });
  const email = values.email.trim();
  if (email !== "" && !(email.length <= MAX_EMAIL_LENGTH && EMAIL_PATTERN.test(email)))
    problems.email = tp(locale, "wp.contacts.error.email");
  return problems;
}

/**
 * API-40.9's set, from values with no problems: the phones, WhatsApp as one of them, and the email
 * with `isPublic` always sent (S-59); a phone never carries `isPublic` (the API refuses false).
 */
export function contactsOf(values: ContactValues): ContactInput[] {
  const phones = values.phones.map((typed) => phoneNumberOf(typed) as string);
  const contacts: ContactInput[] = phones.map((value, index) => ({
    kind: PHONE,
    value,
    isPrimary: index === values.primaryPhone,
  }));
  if (values.whatsApp !== null)
    contacts.push({ kind: WHATSAPP, value: phones[values.whatsApp], isPrimary: true });
  const email = values.email.trim();
  if (email !== "")
    contacts.push({ kind: EMAIL, value: email, isPrimary: true, isPublic: values.isEmailPublic });
  return contacts;
}

export function isSameContacts(first: ContactValues, second: ContactValues): boolean {
  return JSON.stringify(first) === JSON.stringify(second);
}
