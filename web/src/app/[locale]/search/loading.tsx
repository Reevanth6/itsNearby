"use client";

import { useParams } from "next/navigation";
import { ResultSkeletons } from "@/components/search/ResultSkeletons";

/** Shown at once on the way to the results, while the server renders their frame (UX-ST-01). */
export default function LoadingSearch() {
  const { locale } = useParams<{ locale: string }>();
  return (
    <main>
      <ResultSkeletons locale={locale === "kn" ? "kn" : "en"} />
    </main>
  );
}
