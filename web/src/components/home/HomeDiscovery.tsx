"use client";

import type { ReactNode } from "react";
import { LocationChip } from "@/components/location/LocationChip";
import { useOrigin } from "@/components/location/use-origin";
import { SearchBox } from "@/components/search/SearchBox";
import type { Locale } from "@/lib/i18n";
import { NearbySection } from "./NearbySection";

const SEARCH_FORM_ID = "site-search";

type HomeDiscoveryProps = {
  locale: Locale;
  /** The page's heading, between the chip and the search box. */
  children: ReactNode;
};

/**
 * The home's top (SCR-MC-03, ENG-01): where from, the search, the recent searches and the
 * businesses near there. It asks for the visitor's origin once, for the chip and "Nearby" alike.
 */
export function HomeDiscovery({ locale, children }: HomeDiscoveryProps) {
  const visitor = useOrigin(locale);
  return (
    <>
      {/* Outside the form, so the picker's own fields never submit the search (SCR-MC-02). */}
      <LocationChip locale={locale} visitor={visitor} formId={SEARCH_FORM_ID} />
      {children}
      <SearchBox
        locale={locale}
        formId={SEARCH_FORM_ID}
        action={`/${locale}/search`}
        showRecentSearches
      />
      <NearbySection locale={locale} origin={visitor.origin} />
    </>
  );
}
