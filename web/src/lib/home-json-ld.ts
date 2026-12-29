import { BRAND_NAME } from "@/lib/brand";
import type { Locale } from "@/lib/i18n";
import { absoluteUrl } from "@/lib/site";

/** The home page's data for search engines: which site this is, and how to search it (02 §4.2). */
export function homeJsonLd(locale: Locale) {
  return {
    "@context": "https://schema.org",
    "@type": "WebSite",
    name: BRAND_NAME,
    url: absoluteUrl(`/${locale}`),
    inLanguage: `${locale}-IN`,
    potentialAction: {
      "@type": "SearchAction",
      target: {
        "@type": "EntryPoint",
        urlTemplate: absoluteUrl(`/${locale}/search?q={search_term_string}`),
      },
      "query-input": "required name=search_term_string",
    },
  };
}
