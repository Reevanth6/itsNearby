"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import "@/components/profile/profile.css";
import { parseBranchSegment, profilePath } from "@/lib/branch-path";
import { readBusinessLink, type BusinessLink } from "@/lib/business-link";
import { isLocale, t, type Locale } from "@/lib/i18n";
import { usePageTitle } from "@/lib/use-page-title";

// An offer that isn't listed now (ST-066 design §4, A-4). The API doesn't tell a removed offer from
// a made-up id, so nothing here says the business stopped selling it, or repeats the path's words.
// Next gives this page no props: the business in the path is asked for by the browser, and named
// only when it is public.
export default function OfferNotFound() {
  const { locale, branchPath } = useParams<{ locale: string; branchPath: string }>();
  const pageLocale = isLocale(locale) ? locale : "en";
  const branchId = parseBranchSegment(branchPath)?.id ?? null;
  const title = t(pageLocale, "offer.goneTitle");
  usePageTitle(title);
  const [business, setBusiness] = useState<BusinessLink | null>(null);

  useEffect(() => {
    if (branchId === null) return;
    const reading = new AbortController();
    void readBusinessLink(branchId, pageLocale, reading.signal).then((found) => {
      if (!reading.signal.aborted) setBusiness(found);
    });
    return () => reading.abort();
  }, [branchId, pageLocale]);

  return (
    <main className="profile">
      <h1>{title}</h1>
      <p>
        <Link href={`/${pageLocale}/search`} className="offers-see-all">
          {t(pageLocale, "profile.backToSearch")}
        </Link>
      </p>
      {/* Under the link already there, which it must not move, and announced when it comes. */}
      <div aria-live="polite">
        {business !== null && (
          <p>
            <Link
              href={profilePath(pageLocale, business.id, business.slug)}
              className="offers-see-all"
            >
              {/* One flex item, so the words and the name stay one sentence. */}
              <span>
                <SeeBusiness locale={pageLocale} name={business.name} />
              </span>
            </Link>
          </p>
        )}
      </div>
    </main>
  );
}

/** "See what {name} offers", the name isolated wherever the language puts it (S-84, S-16). */
function SeeBusiness({ locale, name }: { locale: Locale; name: string }) {
  const [before, after] = t(locale, "offer.seeBusiness").split("{name}");
  return (
    <>
      {before}
      <bdi>{name}</bdi>
      {after}
    </>
  );
}
