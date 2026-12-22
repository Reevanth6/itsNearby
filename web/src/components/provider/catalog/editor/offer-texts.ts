// Text as the API counts and checks it (ST-053 slice e2; design §41.10; D-E2-8, S-76, S-96): NFKC,
// trimmed, and its length in UTF-16 units (`OfferTexts.Normalised`), so a Kannada letter can count
// two or three. The page refuses the controls and bidi controls a pasted text brings
// (`VisibleText` refuses more; its `invalid` is mapped to the same words). Contacts and links are
// the API's to judge. Code points are compared as numbers, so no invisible character is written
// in this file.

const LINE_FEED = 0x0a;
const CARRIAGE_RETURN = 0x0d;
/** C0, DEL and C1. */
const CONTROLS: readonly [number, number][] = [
  [0x00, 0x1f],
  [0x7f, 0x9f],
];
/** U+200E/F, U+202A–U+202E and U+2066–U+2069; never U+200C/D, which Kannada needs. */
const BIDI_CONTROLS: readonly [number, number][] = [
  [0x200e, 0x200f],
  [0x202a, 0x202e],
  [0x2066, 0x2069],
];

export function normalised(text: string): string {
  return text.normalize("NFKC").trim();
}

/** The length the API checks. */
export function apiLength(text: string): number {
  return normalised(text).length;
}

/** A control or bidi control; a line break only where the field takes one (descriptions). */
export function hasHiddenCharacter(text: string, allowsLineBreaks: boolean): boolean {
  return [...text].some((character) => {
    const code = character.codePointAt(0) as number;
    if (allowsLineBreaks && (code === LINE_FEED || code === CARRIAGE_RETURN)) return false;
    return [...CONTROLS, ...BIDI_CONTROLS].some(([low, high]) => code >= low && code <= high);
  });
}

export type TextRule = {
  field: string;
  minimum: number;
  maximum: number;
  isRequired?: boolean;
  allowsLineBreaks?: boolean;
};

/** One text's problem code, or null; an empty optional text has none. */
export function textCodeOf(text: string, rule: TextRule): string | null {
  const length = apiLength(text);
  if (length === 0) return rule.isRequired === true ? "required" : null;
  if (hasHiddenCharacter(text, rule.allowsLineBreaks === true)) return "invalid";
  if (length < rule.minimum) return "too_short";
  if (length > rule.maximum) return "too_long";
  return null;
}

/**
 * 08 G-1, as `OfferFieldRules.UnitRegex`: letters of any script, digits, spaces, `. / - ²` and
 * the joiners, with a letter or a digit, and not digits only.
 */
const UNIT = new RegExp(
  `^(?=.*[\\p{L}\\p{Nd}])[\\p{L}\\p{M}\\p{Nd} ./²${String.fromCodePoint(0x200c, 0x200d)}-]+$`,
  "u",
);

export function isUnitText(text: string): boolean {
  const plain = normalised(text);
  return UNIT.test(plain) && !/^[\d ]+$/.test(plain);
}

/** `OfferFieldRules.SkuRegex`, on the trimmed text. */
export function isSku(text: string): boolean {
  return /^[A-Za-z0-9._/-]{1,64}$/.test(text.trim());
}
