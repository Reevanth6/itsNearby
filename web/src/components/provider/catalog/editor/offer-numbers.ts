// Numbers as a provider types them (ST-053 slice e2; design §41.3 item 5, §41.10; UX E-UX13, D-E19,
// D-E2-3): lakh grouping ("1,49,999"), spaces and Kannada digits are read, and an amount is kept
// as the two-decimal text it means, so it is compared and sent as typed, never rounded.

/** 01 §5.2: amounts up to 1 crore (`OfferFieldRules.MaxAmount`). */
export const MAX_AMOUNT = 10_000_000;
/** `OfferFieldRules.MaxStockQuantity`. */
export const MAX_STOCK_QUANTITY = 1_000_000;
/** `OfferFieldRules.MaxMinHours`. */
export const MAX_MIN_HOURS = 24;

const KANNADA_ZERO = 0x0ce6;
const KANNADA_NINE = 0x0cef;
const ASCII_ZERO = 0x30;
const AMOUNT = /^(\d+)(?:\.(\d{1,2}))?$/;
const WHOLE = /^\d+$/;

export type NumberRead =
  | { status: "empty" }
  | { status: "read"; value: number; text: string }
  | { status: "invalid" }
  | { status: "out-of-range" };

/** Kannada digits as ASCII ones, and the grouping commas and spaces taken out. */
export function plainDigits(typed: string): string {
  const ascii = [...typed]
    .map((character) => {
      const code = character.codePointAt(0) as number;
      const isKannadaDigit = code >= KANNADA_ZERO && code <= KANNADA_NINE;
      return isKannadaDigit ? String.fromCodePoint(code - KANNADA_ZERO + ASCII_ZERO) : character;
    })
    .join("");
  return ascii.replace(/[,\s]/g, "");
}

/**
 * An amount above 0 and at most 1 crore, with at most two decimals: a third is refused, never
 * rounded (`OfferFieldRules.Amount`). `text` is its two-decimal form ("1499.50").
 */
export function readAmount(typed: string): NumberRead {
  const plain = plainDigits(typed);
  if (plain === "") return { status: "empty" };
  const match = AMOUNT.exec(plain);
  if (match === null) return { status: "invalid" };
  const text = decimalOf(match);
  const value = Number(text);
  if (value <= 0 || value > MAX_AMOUNT) return { status: "out-of-range" };
  return { status: "read", value, text };
}

/** A whole number within its range (`TryGetInt32` refuses a fraction, D-E2-3). */
export function readWhole(typed: string, minimum: number, maximum: number): NumberRead {
  const plain = plainDigits(typed);
  if (plain === "") return { status: "empty" };
  if (!WHOLE.test(plain)) return { status: "invalid" };
  const value = Number(plain);
  if (value < minimum || value > maximum) return { status: "out-of-range" };
  return { status: "read", value, text: String(value) };
}

/**
 * An attribute's NUMBER or UNIT_NUMBER: negative or not, at most the amount ceiling either way and
 * two decimals (`AttributeRules.IsPlainNumber`), so a phone number is not one.
 */
export function readAttributeNumber(typed: string): NumberRead {
  const plain = plainDigits(typed);
  if (plain === "") return { status: "empty" };
  const sign = plain.startsWith("-") ? "-" : "";
  const match = AMOUNT.exec(plain.slice(sign.length));
  if (match === null) return { status: "invalid" };
  const text = `${sign}${decimalOf(match)}`;
  const value = Number(text);
  if (Math.abs(value) > MAX_AMOUNT) return { status: "out-of-range" };
  return { status: "read", value, text };
}

/** "0012.5" as "12.50". */
function decimalOf(match: RegExpExecArray): string {
  return `${BigInt(match[1] as string)}.${(match[2] ?? "").padEnd(2, "0")}`;
}
