import Link from "next/link";
import { AccountNav } from "@/components/AccountNav";
import { BrandLogo } from "@/components/BrandLogo";
import { otherLocale, t, type Locale } from "@/lib/i18n";
import { isKannadaOffered } from "@/lib/offered-locales";

/**
 * The customer site header: the home link, a language switch to this same page while there is a
 * second language (ST-096), the business link and the account link. `path` is this page below the
 * locale, query included ("" on the home).
 */
export function SiteHeader({ locale, path }: { locale: Locale; path: string }) {
  const switchLocale = otherLocale(locale);

  return (
    <header className="top">
      <Link href={`/${locale}`} className="brand">
        <BrandLogo />
      </Link>
      <nav>
        {/* The label is written in the other language, so mark it (WCAG 2.1 AA 3.1.2). */}
        {isKannadaOffered() && (
          <>
            <Link href={`/${switchLocale}${path}`} lang={switchLocale} hrefLang={switchLocale}>
              {t(locale, "nav.otherLanguage")}
            </Link>{" "}
            ·{" "}
          </>
        )}
        <Link href="/provider">{t(locale, "nav.provider")}</Link> ·{" "}
        <AccountNav locale={locale} returnTo={`/${locale}${path}`} />
      </nav>
    </header>
  );
}
