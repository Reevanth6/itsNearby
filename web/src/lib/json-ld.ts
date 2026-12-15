// JSON-LD inside <script type="application/ld+json"> (ST-042 design §1.6, security review S-4).
// Names and descriptions come from providers, so "</script>" in one must not end the block (stored
// XSS): <, > and & are written as \u escapes, which JSON readers decode back. U+2028 and U+2029 are
// escaped too, as older script parsers treat them as line ends.
const UNSAFE_IN_SCRIPT = /[<>&\u2028\u2029]/g;

export function jsonLdText(value: unknown): string {
  return JSON.stringify(value).replace(
    UNSAFE_IN_SCRIPT,
    (character) => `\\u${character.charCodeAt(0).toString(16).padStart(4, "0")}`,
  );
}
