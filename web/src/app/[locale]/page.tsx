import Link from "next/link";
import { notFound } from "next/navigation";
import { AccountNav } from "@/components/account-nav";
import { getCategories } from "@/lib/api";
import { isLocale, otherLocale, t } from "@/lib/i18n";

// SCR-WC unified home (D009): search box first, category shortcuts below. SSR for SEO (ARC-07.1).
export default async function Home({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const categories = await getCategories(locale);
  const switchLocale = otherLocale(locale);

  return (
    <main>
      <header className="top">
        <strong>{t(locale, "app.name")}</strong>
        <nav>
          {/* The label is written in the other language, so mark it (WCAG 2.1 AA 3.1.2). */}
          <Link href={`/${switchLocale}`} lang={switchLocale} hrefLang={switchLocale}>
            {t(locale, "nav.otherLanguage")}
          </Link>{" "}
          · <Link href="/provider">{t(locale, "nav.provider")}</Link> ·{" "}
          <AccountNav locale={locale} returnTo={`/${locale}`} />
        </nav>
      </header>

      <h1>{t(locale, "home.tagline")}</h1>

      <form className="search" action={`/${locale}/search`} role="search">
        <input
          name="q"
          placeholder={t(locale, "search.placeholder")}
          aria-label={t(locale, "search.placeholder")}
        />
        <button type="submit">{t(locale, "search.button")}</button>
      </form>

      <h2>{t(locale, "home.categories")}</h2>
      {categories.length === 0 ? (
        <p className="muted">{t(locale, "home.noCategories")}</p>
      ) : (
        <ul className="grid">
          {categories.map((category) => (
            <li key={category.id} className="card">
              <Link href={`/${locale}/c/${category.slug}`}>{category.name}</Link>
            </li>
          ))}
        </ul>
      )}
    </main>
  );
}
