import type { Locale } from "@/lib/i18n";

// A placeholder origin: a path that resolves to any other origin came from outside the site.
const SITE = "https://site.invalid";

/**
 * The sign-in page for a guest action, coming back to `returnTo` afterwards (ADR-12, SCR-MC-18).
 */
export function signInHref(locale: Locale, returnTo: string): string {
  return `/${locale}/signin?returnTo=${encodeURIComponent(returnTo)}`;
}

/**
 * Where to go after sign-in: a path on this site only, so a crafted link can't send the user
 * elsewhere (`//evil.example`, `/\evil.example`, `https://…`). The query is kept, so `?action=call`
 * survives (ADR-12). Anything else, or the sign-in page itself, goes to the home page.
 */
export function safeReturnTo(value: string | string[] | undefined, locale: Locale): string {
  const home = `/${locale}`;
  if (typeof value !== "string" || !value.startsWith("/")) return home;
  const url = addressOf(value);
  if (url === null) return home;
  // Dot segments can collapse into a leading "//" ("/..//evil.example"), which a browser reads as
  // another host.
  if (url.origin !== SITE || url.pathname.startsWith("//")) return home;
  // The sign-in page, with or without a locale (the middleware sends a bare /signin there too).
  if (/^\/((en|kn)\/)?signin(\/|$)/.test(url.pathname)) return home;
  return `${url.pathname}${url.search}${url.hash}`;
}

/** The address a path stands for on this site; null for one that isn't an address, such as `//`. */
function addressOf(path: string): URL | null {
  try {
    return new URL(path, SITE);
  } catch {
    return null;
  }
}
