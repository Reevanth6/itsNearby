"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { t, type Locale } from "@/lib/i18n";
import { cameFromResults } from "@/lib/results-return";
import { Icon } from "./Icon";

/**
 * "Back to results", only on a page opened from them: it steps back, so the list keeps its place.
 */
export function BackToResults({ locale }: { locale: Locale }) {
  const router = useRouter();
  const [isShown, setShown] = useState(false);
  useEffect(() => {
    if (cameFromResults()) setShown(true);
  }, []);
  if (!isShown) return null;
  return (
    <button type="button" className="back-to-results" onClick={() => router.back()}>
      <Icon name="back" />
      {t(locale, "results.back")}
    </button>
  );
}
