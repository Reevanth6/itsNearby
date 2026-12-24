"use client";

import { FaultScreen } from "@/components/faults/FaultScreen";
import { useProviderLocale } from "@/components/provider/ProviderLocale";

/** A provider page that failed (ST-088), in the language the person chose for these pages. */
export default function ProviderFault({ error, reset }: { error: Error; reset: () => void }) {
  const { locale } = useProviderLocale();
  return (
    <FaultScreen error={error} reset={reset} locale={locale} homePath="/provider" mayLoseChanges />
  );
}
