import { CategoryShortcuts } from "@/components/CategoryShortcuts";
import { getClusters } from "@/lib/api";
import type { Locale } from "@/lib/i18n";

/**
 * What the search page offers while nothing is typed (DEC-027 step 1): the home page's category
 * shortcuts. A server component that the page renders under Suspense, so the page's frame never
 * waits for the request behind it.
 */
export async function StartSuggestions({ locale }: { locale: Locale }) {
  const shortcuts = await getClusters(locale, { shortcuts: true });
  return <CategoryShortcuts locale={locale} clusters={shortcuts} />;
}
