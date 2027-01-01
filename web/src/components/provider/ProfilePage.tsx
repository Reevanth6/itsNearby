"use client";

import { useEffect, useState } from "react";
import { getCategory } from "@/lib/api";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { useTabTitle } from "@/lib/use-page-title";
import { BusinessProfileForm } from "./BusinessProfileForm";
import { OperationalStatusForm } from "./OperationalStatusForm";
import { useProviderLocale } from "./ProviderLocale";
import { businessName } from "./ProviderShell";
import { useBusiness } from "./useProviderBusiness";

// SCR-WP-04, the business profile (ST-053 slice b; design §12, §17.3): its details, its categories
// by name (read-only until the taxonomy picker exists, §20 U5), and whether it is open.

export function ProfilePage() {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const categoryNames = useCategoryNames(business.categoryIds, locale);
  const heading = tp(locale, "wp.profile.title");
  useTabTitle(
    tp(locale, "wp.shell.pageTitle", { page: heading, business: businessName(business, locale) }),
  );
  return (
    <>
      <h1>{heading}</h1>
      <BusinessProfileForm categoryNames={categoryNames} />
      <OperationalStatusForm />
    </>
  );
}

/**
 * The categories' names in the page's language, in the business's order (at most 10, API-40.3).
 * A category the taxonomy can't name now (hidden, or the API unreachable) is left out.
 */
function useCategoryNames(categoryIds: readonly string[], locale: Locale): string[] {
  const [names, setNames] = useState<string[]>([]);
  const key = categoryIds.join(",");
  useEffect(() => {
    let isCurrent = true;
    const ids = key === "" ? [] : key.split(",");
    void Promise.all(ids.map((id) => getCategory(id, locale))).then((lookups) => {
      if (!isCurrent) return;
      setNames(lookups.flatMap((lookup) => (lookup.status === "found" ? [lookup.value.name] : [])));
    });
    return () => {
      isCurrent = false;
    };
  }, [key, locale]);
  return names;
}
