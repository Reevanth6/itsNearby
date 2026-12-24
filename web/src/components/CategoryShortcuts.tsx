import { clusterIcon } from "@/components/Icon";
import { LinkGrid } from "@/components/LinkGrid";
import type { Cluster, Lookup } from "@/lib/api";
import { t, type Locale } from "@/lib/i18n";

type ShortcutsProps = { locale: Locale; clusters: Lookup<Cluster[]> };

/**
 * "Browse categories": the clusters the admin chose, in their order and only those that have
 * categories (08 G-4, DEC-011), then "All categories", so every category stays reachable
 * (SCR-MC-03). On the home page, and on the search page while nothing is typed (DEC-027 step 1).
 */
export function CategoryShortcuts({ locale, clusters }: ShortcutsProps) {
  const shortcuts =
    clusters.status === "found"
      ? clusters.value.map((cluster) => ({
          key: cluster.code,
          href: `/${locale}/categories?cluster=${encodeURIComponent(cluster.code)}`,
          label: cluster.name,
          icon: clusterIcon(cluster.code),
        }))
      : [];
  const allCategories = {
    key: "all",
    href: `/${locale}/categories`,
    label: t(locale, "home.allCategories"),
    icon: "grid" as const,
  };

  return (
    <>
      <h2>{t(locale, "home.categories")}</h2>
      {clusters.status !== "found" && (
        <p className="muted">{t(locale, "categories.unavailable")}</p>
      )}
      <LinkGrid tiles={[...shortcuts, allCategories]} />
    </>
  );
}
