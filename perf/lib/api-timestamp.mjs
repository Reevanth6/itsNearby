// API timestamps for the k6 scripts (ST-033): the API writes `yyyy-MM-ddTHH:mm:ss.FFFFFFF'Z'`,
// so a time has 0 to 7 decimal places of a second (trailing zeros dropped), while the ECMAScript
// date time string format, the only form every runtime (k6's included) is required to read with
// Date.parse, has exactly 3.

/** The decimal places of a second in the ECMAScript date time string format: milliseconds. */
const MILLISECOND_DIGITS = 3;

/**
 * The API timestamp with exactly 3 decimal places (cut or padded with zeros), or none when it has
 * none, so Date.parse reads it in any JavaScript runtime. Anything else comes back as text
 * Date.parse can't read.
 * @param {unknown} apiTimestamp
 * @returns {string}
 */
export function toReadableTimestamp(apiTimestamp) {
  return String(apiTimestamp).replace(
    /\.(\d+)/,
    (_, digits) => `.${digits.slice(0, MILLISECOND_DIGITS).padEnd(MILLISECOND_DIGITS, "0")}`,
  );
}
