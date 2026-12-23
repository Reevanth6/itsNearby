import { dayName } from "@/lib/hours-text";
import { format, t, type Locale } from "@/lib/i18n";
import type { AttributeDefinition, OfferCategory } from "@/lib/offer-category";
import type { OfferDetail } from "@/lib/offer-detail";
import { cardPriceInput, offerPriceText, type PriceWords } from "@/lib/offer-price";
import type { PublicBranch } from "@/lib/profile-api";

// What an offer's page says, apart from how it is drawn (ST-066 design §4).

/** DEC-073 item 3: nothing of a permanently closed business is for sale, so no price or stock. */
export const isForSale = (branch: Pick<PublicBranch, "operationalStatus">) =>
  branch.operationalStatus !== "PERMANENTLY_CLOSED";

export function detailPriceWords(locale: Locale, offer: OfferDetail): PriceWords {
  return offerPriceText(locale, { ...cardPriceInput(offer.price), mrp: offer.mrp });
}

/** The description in the page's language, else the other one with its language. */
export function descriptionOf(
  offer: Pick<OfferDetail, "description" | "descriptionKn">,
  locale: Locale,
): { text: string; lang: Locale } | null {
  const english = offer.description && { text: offer.description, lang: "en" as const };
  const kannada = offer.descriptionKn && { text: offer.descriptionKn, lang: "kn" as const };
  return (locale === "kn" ? kannada || english : english || kannada) || null;
}

export type Fact = { key: string; label: string; value: string };

/**
 * The details in the category's order, with their labels and units. A key the category doesn't
 * define isn't said, nor a code without a label: a code means nothing to a customer (U-9).
 */
export function attributeFacts(
  attributes: OfferDetail["attributes"],
  category: OfferCategory,
  locale: Locale,
): Fact[] {
  return category.attributes.flatMap((definition) => {
    const raw = attributes.get(definition.key);
    const value = raw === undefined ? null : valueText(definition, raw, locale);
    return value === null ? [] : [{ key: definition.key, label: definition.label, value }];
  });
}

function valueText({ kind, unit, choices }: AttributeDefinition, raw: string, locale: Locale) {
  if (kind === "BOOLEAN") return t(locale, raw === "true" ? "offer.yes" : "offer.no");
  if (kind === "ENUM") return choices.find((choice) => choice.value === raw)?.label ?? null;
  return unit === null ? raw : format(t(locale, "offer.valueWithUnit"), { value: raw, unit });
}

const DAY_CODES = ["MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"];

/** "Monday, Wednesday": a batch's days in the week's order. */
export function batchDaysText(days: readonly string[], locale: Locale): string {
  return DAY_CODES.flatMap((code, index) =>
    days.includes(code) ? [dayName(locale, index + 1)] : [],
  ).join(", ");
}
