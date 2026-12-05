// Grapheme segmentation doesn't depend on the locale, and a segmenter keeps no state between calls.
const characters = new Intl.Segmenter(undefined, { granularity: "grapheme" });

/**
 * The whole characters (grapheme clusters) at the start of `text` that fit in `max` UTF-16 code
 * units, the unit the API and the browser's `maxlength` count (DEC-010). A plain slice could split
 * a Kannada letter from its vowel sign, or a surrogate pair. Android's
 * `Utf16LengthLimitingTextInputFormatter` cuts the same way.
 */
export function cutToCodeUnits(text: string, max: number): string {
  if (text.length <= max) return text;
  let kept = "";
  for (const { segment } of characters.segment(text)) {
    if (kept.length + segment.length > max) break;
    kept += segment;
  }
  return kept;
}
