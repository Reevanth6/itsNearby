import { format, t, type Locale } from "@/lib/i18n";
import type { PriceType } from "@/lib/price-types";
import { rupees } from "@/lib/result-text";
import type { CardPrice } from "@/lib/search-answer";

// One price wording for the customer card and the provider's catalog (ST-053 slice e1; design
// §38.10, D-E17, UX E-UX1, E-UX2; 01 §5.2, ST-060 §4): "₹2,499", "Starting at ₹299", "₹299–₹999",
// "₹400/hour", "Price on enquiry", with the provider's unit after it ("₹1,500 / month"), and the
// minimum hours and the MRP as notes. A quote never shows a number. The unit is the provider's
// own text, so it comes apart from the words around it, to be drawn isolated (S-76, S-84).

const UNIT_PLACE = "{unit}";

/** What a price says, whoever reads it. A unit is taken only by FIXED and STARTING_AT (D-E2). */
export type PriceInput = {
  type: PriceType;
  amount: number | null;
  maxAmount: number | null;
  unit: string | null;
  minHours: number | null;
  mrp: number | null;
};

/** A piece of the price line: the provider's text (a unit) is drawn in its own `<bdi>`. */
export type PricePart = { text: string; isProviderText: boolean };

export type PriceWords = {
  /** The price line, the unit apart from the words around it. */
  parts: PricePart[];
  /** Lines under it: the minimum hours, the MRP. */
  notes: string[];
  /** All of it as one text, for an accessible name. */
  spoken: string;
};

export function offerPriceText(locale: Locale, price: PriceInput): PriceWords {
  const main = mainText(locale, price);
  const unit = price.unit?.trim() ?? "";
  const hasUnit = unit !== "" && (price.type === "FIXED" || price.type === "STARTING_AT");
  const parts = hasUnit ? withUnit(locale, main, unit) : [{ text: main, isProviderText: false }];
  const notes = notesOf(locale, price);
  const line = parts.map((part) => part.text).join("");
  return { parts, notes, spoken: [line, ...notes].join(", ") };
}

/** A search card's price as the wording takes it: the card carries no MRP. */
export function cardPriceInput(price: CardPrice): PriceInput {
  if (price.type === "QUOTE")
    return { type: "QUOTE", amount: null, maxAmount: null, unit: null, minHours: null, mrp: null };
  return {
    type: price.type,
    amount: price.amountInr,
    maxAmount: price.maxAmountInr,
    unit: price.unit,
    minHours: price.minHours,
    mrp: null,
  };
}

function mainText(locale: Locale, price: PriceInput): string {
  // A price without an amount can't be said as a number: it reads as a quote does.
  if (price.type === "QUOTE" || price.amount === null) return t(locale, "trust.priceQuote");
  const amount = rupees(price.amount);
  switch (price.type) {
    case "FIXED":
      return format(t(locale, "card.price"), { amount });
    case "STARTING_AT":
      return price.maxAmount === null
        ? format(t(locale, "trust.priceStartingAt"), { amount })
        : format(t(locale, "trust.priceRange"), { amount, max: rupees(price.maxAmount) });
    case "HOURLY":
      return format(t(locale, "trust.priceHourly"), { amount });
  }
}

/** "{price} / {unit}" with the unit its own part, wherever the language puts it. */
function withUnit(locale: Locale, main: string, unit: string): PricePart[] {
  const template = t(locale, "trust.pricePerUnit");
  const at = template.indexOf(UNIT_PLACE);
  const before = format(template.slice(0, at), { price: main });
  const after = format(template.slice(at + UNIT_PLACE.length), { price: main });
  return [
    { text: before, isProviderText: false },
    { text: unit, isProviderText: true },
    { text: after, isProviderText: false },
  ].filter((part) => part.text !== "");
}

function notesOf(locale: Locale, price: PriceInput): string[] {
  if (price.type === "QUOTE") return [];
  const notes: string[] = [];
  if (price.type === "HOURLY" && price.minHours !== null)
    notes.push(
      price.minHours === 1
        ? t(locale, "trust.minHour")
        : format(t(locale, "trust.minHours"), { hours: price.minHours }),
    );
  if (price.mrp !== null) notes.push(format(t(locale, "trust.mrp"), { mrp: rupees(price.mrp) }));
  return notes;
}
