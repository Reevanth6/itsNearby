import type { Metadata } from "next";
import Link from "next/link";
import { notFound, permanentRedirect } from "next/navigation";
import { cache } from "react";
import { OfferList } from "@/components/profile/OfferList";
import { StatusBanner } from "@/components/profile/ProfileView";
import "@/components/profile/profile.css";
import { SiteHeader } from "@/components/SiteHeader";
import { getBranchOffers } from "@/lib/branch-offers-api";
import { branchSegment, parseBranchSegment, profilePath } from "@/lib/branch-path";
import { BRAND_NAME } from "@/lib/brand";
import { format, isLocale, t, type Locale } from "@/lib/i18n";
import { getPublicBranch, shopTitleOf, type PublicBranch } from "@/lib/profile-api";
import type { OffersPage } from "@/lib/public-offers";
import { pageAlternates, siteUrl } from "@/lib/site";

type OffersPageProps = { params: Promise<{ locale: string; branchPath: string }> };

type ListLookup = {
  locale: Locale;
  /** Null when the branch, or its offers, couldn't be read. */
  branch: PublicBranch | null;
  page: OffersPage | null;
};

// ST-066 design §3: /{locale}/b/{branch}/offers, everything a business sells, by title. Its first
// page is drawn here from the guest cache; a `?cursor=` in the page's own URL is ignored (S-2).
export default async function BranchOffers({ params }: OffersPageProps) {
  const { locale: asked, branchPath } = await params;
  const { locale, branch, page } = await lookupOf(asked, branchPath);
  const segment = branch === null ? branchPath : branchSegment(branch.id, branch.slug);
  const path = `/b/${segment}/offers`;
  if (branchPath !== segment) permanentRedirect(`/${locale}${path}`);
  // DEC-073 item 3: nothing of a closed business is for sale; its banner says it has closed.
  const isClosed = branch?.operationalStatus === "PERMANENTLY_CLOSED";
  return (
    <main className="profile">
      <SiteHeader locale={locale} path={path} />
      <h1>{t(locale, "offers.title")}</h1>
      {branch !== null && <Business locale={locale} branch={branch} />}
      {isClosed ? null : branch === null || page === null ? (
        <>
          <p>{t(locale, "offers.unavailable")}</p>
          <p>
            {/* A plain link: a client navigation could answer with the failed page it kept. */}
            <a href={`/${locale}${path}`} className="offers-see-all">
              {t(locale, "results.retry")}
            </a>
          </p>
        </>
      ) : (
        <Offers locale={locale} branch={branch} page={page} />
      )}
    </main>
  );
}

/** Whose list it is, with what its profile says first when it is closed or unmanaged. */
function Business({ locale, branch }: { locale: Locale; branch: PublicBranch }) {
  return (
    <>
      <p>
        <Link href={profilePath(locale, branch.id, branch.slug)} className="offers-see-all">
          <bdi>{shopTitleOf(branch, locale).full}</bdi>
        </Link>
      </p>
      <StatusBanner locale={locale} status={branch.operationalStatus} />
      {branch.managementStatus === "UNMANAGED" && (
        <p className="notice">{t(locale, "profile.unmanagedNotice")}</p>
      )}
    </>
  );
}

type OffersProps = { locale: Locale; branch: PublicBranch; page: OffersPage };

function Offers({ locale, branch, page }: OffersProps) {
  if (page.offers.length === 0) return <p>{t(locale, "offers.empty")}</p>;
  const { id, slug } = branch;
  return <OfferList locale={locale} branch={{ id, slug }} first={page} now={Date.now()} />;
}

export async function generateMetadata({ params }: OffersPageProps): Promise<Metadata> {
  const { locale: asked, branchPath } = await params;
  const { locale, branch } = await lookupOf(asked, branchPath);
  // The offers' own pages are what search engines keep, never this list of them.
  const robots = { index: false, follow: true };
  if (branch === null) return { title: `${t(locale, "offers.title")} | ${BRAND_NAME}`, robots };
  const { full: name } = shopTitleOf(branch, locale);
  return {
    metadataBase: siteUrl(),
    title: format(t(locale, "offers.metaTitle"), { name }),
    alternates: pageAlternates(locale, `/b/${branchSegment(branch.id, branch.slug)}/offers`),
    robots,
  };
}

/** The branch and its first page, read once for the page and its metadata. */
const lookupOf = cache(async (locale: string, branchPath: string): Promise<ListLookup> => {
  if (!isLocale(locale)) notFound();
  const segment = parseBranchSegment(branchPath);
  if (segment === null) notFound();
  const [branch, page] = await Promise.all([
    getPublicBranch(segment.id, locale),
    getBranchOffers(segment.id, locale),
  ]);
  if (branch.status === "notFound" || page.status === "notFound") notFound();
  return {
    locale,
    branch: branch.status === "found" ? branch.value : null,
    page: page.status === "found" ? page.value : null,
  };
});
