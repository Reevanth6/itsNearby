import { locales, type Locale } from "@/lib/i18n";

// Which languages people are offered: what is linked, redirected to and indexed.
// English only at launch (DEC-071, ST-096); the Kannada pages and copy stay in the code.

/**
 * `NEXT_PUBLIC_LANGUAGES=en,kn` at build brings Kannada back; anything else is English alone. The
 * name is written out in full, as Next.js puts the value in at build only then.
 */
export const isKannadaOffered = (): boolean => process.env.NEXT_PUBLIC_LANGUAGES === "en,kn";

export const offeredLocales = (): readonly Locale[] => (isKannadaOffered() ? locales : ["en"]);

// The legal pages and the grievance page are English only in R0 (Kannada deferred, DEC-047 Q1).
const ENGLISH_ONLY_PATHS = new Set([
  "/legal/privacy",
  "/legal/terms",
  "/legal/grievance-officer",
  "/legal/about",
  "/legal/how-results-are-ordered",
  "/legal/verified-business",
  "/grievance",
]);

/** Whether the page at `path`, below the language, is in English alone whatever is offered. */
export const isEnglishOnlyPath = (path: string): boolean => ENGLISH_ONLY_PATHS.has(path);

export const isOfferedLocale = (value: string): value is Locale =>
  offeredLocales().some((locale) => locale === value);
