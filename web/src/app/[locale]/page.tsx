import { notFound } from "next/navigation";
import { LinkGrid } from "@/components/LinkGrid";
import { SiteHeader } from "@/components/SiteHeader";
import { getClusters } from "@/lib/api";
import { isLocale, t } from "@/lib/i18n";

// SCR-WC unified home (D009): search box first, then the cluster shortcuts and "All categories"
// (SCR-MC-03, DEC-011). SSR for SEO (ARC-07.1).
export default async function Home({ params }: { params: Promise<{ locale: string }> }) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  // Admin-chosen, in their order, only clusters that have categories (08 G-4).
  const shortcuts = await getClusters(locale, { shortcuts: true });
  const shortcutTiles =
    shortcuts.status === "found"
      ? shortcuts.value.map((cluster) => ({
          key: cluster.code,
          href: `/${locale}/categories?cluster=${encodeURIComponent(cluster.code)}`,
          label: cluster.name,
        }))
      : [];

  return (
    <main>
      <SiteHeader locale={locale} path="" />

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
      {shortcuts.status !== "found" && (
        <p className="muted">{t(locale, "categories.unavailable")}</p>
      )}
      {/* "All categories" is always last, so every category stays reachable (SCR-MC-03). */}
      <LinkGrid
        tiles={[
          ...shortcutTiles,
          {
            key: "all",
            href: `/${locale}/categories`,
            label: t(locale, "home.allCategories"),
          },
        ]}
      />
    </main>
  );
}
