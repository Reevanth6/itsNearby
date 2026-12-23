import type { Locale } from "@/lib/i18n";
import { offeredLocales } from "@/lib/offered-locales";
import type { SitemapEntry } from "@/lib/sitemap-entries";

// sitemaps.org XML for the site (ST-042 design §7, UX-WEB-01): each page once per language, each
// with its hreflang alternates (en-IN, kn-IN, x-default), and an index over the parts, since one
// sitemap holds at most 50 000 URLs.

/** Pages per part: each is listed in both languages, so a part holds 50 000 URLs at most. */
export const PAGES_PER_PART = 25_000;

const HREFLANG = { en: "en-IN", kn: "kn-IN" } as const;

/** How many parts the entries fill; at least one, so the index is never empty. */
export function partCount(entries: readonly SitemapEntry[]): number {
  return Math.max(1, Math.ceil(entries.length / PAGES_PER_PART));
}

/** Part `index` (0-based) of the entries, or null when there is no such part. */
export function partOf(entries: readonly SitemapEntry[], index: number): SitemapEntry[] | null {
  if (!Number.isInteger(index) || index < 0 || index >= partCount(entries)) return null;
  return entries.slice(index * PAGES_PER_PART, (index + 1) * PAGES_PER_PART);
}

export function sitemapIndexXml(partUrls: readonly string[]): string {
  const parts = partUrls.map((url) => `<sitemap><loc>${escapeXml(url)}</loc></sitemap>`);
  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<sitemapindex xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
    ...parts,
    "</sitemapindex>",
    "",
  ].join("\n");
}

/** A urlset of the entries, each in every offered language, with `origin` the site's address. */
export function urlsetXml(entries: readonly SitemapEntry[], origin: string): string {
  const urls = entries.flatMap((entry) =>
    offeredLocales().map((locale) => urlXml(entry, locale, origin)),
  );
  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" ' +
      'xmlns:xhtml="http://www.w3.org/1999/xhtml">',
    ...urls,
    "</urlset>",
    "",
  ].join("\n");
}

function urlXml(entry: SitemapEntry, locale: Locale, origin: string): string {
  const at = (pageLocale: string) => escapeXml(`${origin}/${pageLocale}${entry.path}`);
  const alternates = offeredLocales().map(
    (other) => `<xhtml:link rel="alternate" hreflang="${HREFLANG[other]}" href="${at(other)}"/>`,
  );
  const lastModified = entry.lastModified
    ? `<lastmod>${escapeXml(entry.lastModified)}</lastmod>`
    : "";
  return [
    `<url><loc>${at(locale)}</loc>${lastModified}`,
    ...alternates,
    `<xhtml:link rel="alternate" hreflang="x-default" href="${at("en")}"/></url>`,
  ].join("");
}

function escapeXml(text: string): string {
  return text
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&apos;");
}
