import type { Metadata } from "next";
import type { Locale } from "@/lib/i18n";
import { isKannadaOffered } from "@/lib/offered-locales";

// The site's public address and each page's canonical and language links (ST-042, UX-WEB-01).

export const DEFAULT_SITE_URL = "http://localhost:3000";

/** WEB_SITE_URL, read on the server; the local address when unset. */
export function siteUrl(): URL {
  return new URL(process.env.WEB_SITE_URL?.trim() || DEFAULT_SITE_URL);
}

/** The absolute URL of a site path ("/en/b/…"). */
export function absoluteUrl(path: string): string {
  return new URL(path, siteUrl()).toString();
}

/**
 * The canonical link of `/{locale}{path}` and its hreflang alternates: en-IN, kn-IN while Kannada
 * is offered (ST-096), and x-default (English). `path` is the page below the locale, with
 * a query only when that names another page, as a category's "?page=2" does.
 */
export function pageAlternates(locale: Locale, path: string): NonNullable<Metadata["alternates"]> {
  return {
    canonical: `/${locale}${path}`,
    languages: {
      "en-IN": `/en${path}`,
      ...(isKannadaOffered() && { "kn-IN": `/kn${path}` }),
      "x-default": `/en${path}`,
    },
  };
}
