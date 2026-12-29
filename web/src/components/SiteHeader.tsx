import Link from "next/link";
import { AccountNav } from "@/components/AccountNav";
import { BrandLogo } from "@/components/BrandLogo";
import { ForBusinessesLink } from "@/components/business/BusinessLinks";
import { SignOutNotice } from "@/components/SignOutNotice";
import { otherLocale, t, type Locale } from "@/lib/i18n";
import { isEnglishOnlyPath, isKannadaOffered } from "@/lib/offered-locales";

/**
 * The customer site header: the home link, a language switch to this same page while there is a
 * second language (ST-096) and the page is in it, the business link and the account link. `path` is
 * this page below the locale, query included ("" on the home). Under it, a sign-out that isn't
 * finished yet.
 */
export function SiteHeader({ locale, path }: { locale: Locale; path: string }) {
  const switchLocale = otherLocale(locale);

  return (
    <>
      <header className="top">
        {/* The whole home page ahead, so the tap doesn't wait for the network: no page is stored
            (DEC-094), and by itself Next.js fetches only a stored one ahead. It is kept for five
            minutes, so a visit asks for it about once. */}
        <Link href={`/${locale}`} prefetch className="brand">
          <BrandLogo />
        </Link>
        <nav aria-label={t(locale, "nav.label")}>
          {/* The label is written in the other language, so mark it (WCAG 2.1 AA 3.1.2). */}
          {isKannadaOffered() && !isEnglishOnlyPath(path) && (
            <>
              <Link href={`/${switchLocale}${path}`} lang={switchLocale} hrefLang={switchLocale}>
                {t(locale, "nav.otherLanguage")}
              </Link>
            </>
          )}
          <ForBusinessesLink locale={locale}>{t(locale, "nav.provider")}</ForBusinessesLink>
          <AccountNav locale={locale} returnTo={`/${locale}${path}`} />
        </nav>
      </header>
      <SignOutNotice locale={locale} />
    </>
  );
}
