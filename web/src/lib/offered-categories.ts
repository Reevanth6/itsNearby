import type { Locale } from "./i18n";

// DEC-026 item 12 (UX-I18N-03): the server names the URL's category, but it never hears of a
// search the results page pushes itself, such as a category "Did you mean" offers. The page names
// those by the offer, for the tab's life: Back to such an entry, also after leaving the page or a
// sign-out, finds the name here (catalog names, read only for an id the URL holds). Written only
// by a click, so it stays empty on the server (CS-43). The page reads it while rendering, without
// subscribing: that holds while every write is followed by a render (the click's own search).

/** More than a visit offers; the oldest name goes first (CS-42). */
const MAX_NAMES = 50;
const names = new Map<string, string>();

const keyOf = (locale: Locale, categoryId: string) => `${locale} ${categoryId}`;

/** Remembers an offered category's name, in the language the API gave it. */
export function rememberOfferedCategory(locale: Locale, categoryId: string, name: string): void {
  const key = keyOf(locale, categoryId);
  names.delete(key);
  names.set(key, name);
  const [oldest] = names.keys();
  if (names.size > MAX_NAMES) names.delete(oldest);
}

/** The name an offer gave the category in this language, if the page searched it itself. */
export function offeredCategoryName(locale: Locale, categoryId: string): string | null {
  return names.get(keyOf(locale, categoryId)) ?? null;
}
