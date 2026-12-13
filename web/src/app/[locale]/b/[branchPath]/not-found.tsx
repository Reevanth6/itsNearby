"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { isLocale, t } from "@/lib/i18n";

// SCR-MC-07's "no longer available" state (ST-042 design §2): a bad id, or a branch that isn't
// public. Next gives a not-found page no props, so the locale is read from the route.
export default function BranchNotFound() {
  const { locale } = useParams<{ locale: string }>();
  const pageLocale = isLocale(locale) ? locale : "en";

  return (
    <main>
      <h1>{t(pageLocale, "profile.notAvailableTitle")}</h1>
      <p>
        <Link href={`/${pageLocale}/search`}>{t(pageLocale, "profile.backToSearch")}</Link>
      </p>
    </main>
  );
}
