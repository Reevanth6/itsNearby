"use client";

import { useParams } from "next/navigation";
import { FaultScreen } from "@/components/faults/FaultScreen";
import { isLocale } from "@/lib/i18n";

/** A customer page that failed (ST-088); the offer page has a screen of its own. */
export default function CustomerFault({ error, reset }: { error: Error; reset: () => void }) {
  const { locale } = useParams<{ locale: string }>();
  const pageLocale = isLocale(locale) ? locale : "en";
  return (
    <FaultScreen error={error} reset={reset} locale={pageLocale} homePath={`/${pageLocale}`} />
  );
}
