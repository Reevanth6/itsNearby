"use client";

import { useParams, usePathname, useSearchParams } from "next/navigation";
import { useEffect, useRef } from "react";
import { useFaultReport } from "@/components/faults/use-fault-report";
import "@/components/profile/profile.css";
import { isLocale, t } from "@/lib/i18n";
import { profileActionOf } from "@/lib/profile-action";
import { usePageTitle } from "@/lib/use-page-title";

/** The offer couldn't be read (ST-066 design §4): the answer is a 5xx, and this says so. */
export default function OfferUnavailable({ error }: { error: Error }) {
  useFaultReport(error);
  const { locale } = useParams<{ locale: string }>();
  const pathname = usePathname();
  // A call chosen before signing in is still to be made.
  const action = profileActionOf(useSearchParams().get("action") ?? undefined);
  const pageLocale = isLocale(locale) ? locale : "en";
  const title = t(pageLocale, "offer.unavailableTitle");
  usePageTitle(title);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  return (
    <main className="profile">
      <h1 ref={heading} tabIndex={-1}>
        {title}
      </h1>
      <p>{t(pageLocale, "offer.unavailable")}</p>
      <p>
        {/* A plain link asks the server again, where the read is. */}
        <a
          href={action === null ? pathname : `${pathname}?action=${action}`}
          className="offers-see-all"
        >
          {t(pageLocale, "results.retry")}
        </a>
      </p>
      <p>
        <a href={`/${pageLocale}`} className="offers-see-all">
          {t(pageLocale, "fault.home")}
        </a>
      </p>
    </main>
  );
}
