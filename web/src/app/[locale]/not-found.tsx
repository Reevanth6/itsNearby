"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { SiteHeader } from "@/components/SiteHeader";
import { isLocale, t } from "@/lib/i18n";

// An address that no page has, or a page that has nothing to show there (ST-092 design §4.5): the
// look of a shop's "no longer available" page. Next gives a not-found page no props, so the locale
// is read from the route.
export default function NotFound() {
  const { locale } = useParams<{ locale: string }>();
  const pageLocale = isLocale(locale) ? locale : "en";

  return (
    <main>
      <SiteHeader locale={pageLocale} path="" />
      <h1>{t(pageLocale, "missing.title")}</h1>
      <p>{t(pageLocale, "missing.text")}</p>
      <p>
        <Link href={`/${pageLocale}/search`}>{t(pageLocale, "missing.search")}</Link>
      </p>
    </main>
  );
}
