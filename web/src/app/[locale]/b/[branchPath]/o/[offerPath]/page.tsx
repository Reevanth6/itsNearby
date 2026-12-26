import type { Metadata } from "next";
import { notFound, permanentRedirect } from "next/navigation";
import { cache } from "react";
import { BackToResults } from "@/components/BackToResults";
import { OfferView } from "@/components/offer/OfferView";
import { ContactActions } from "@/components/profile/ContactActions";
import { ReportLink } from "@/components/report/ReportLink";
import { SiteHeader } from "@/components/SiteHeader";
import { parseBranchSegment, profilePath } from "@/lib/branch-path";
import { isLocale, type Locale } from "@/lib/i18n";
import { jsonLdText } from "@/lib/json-ld";
import type { OfferCategory } from "@/lib/offer-category";
import type { OfferDetail } from "@/lib/offer-detail";
import { isForSale } from "@/lib/offer-facts";
import { offerJsonLd } from "@/lib/offer-json-ld";
import { offerMetaDescription, offerMetaTitle } from "@/lib/offer-metadata";
import { getOfferCategory, getPublicOffer } from "@/lib/offer-page-api";
import { offerPagePath } from "@/lib/offer-path";
import { profileActionOf } from "@/lib/profile-action";
import { getPublicBranch, shopTitleOf, type PublicBranch } from "@/lib/profile-api";
import { absoluteUrl, pageAlternates, siteUrl } from "@/lib/site";

type SearchParam = string | string[] | undefined;

type OfferPageProps = {
  params: Promise<{ locale: string; branchPath: string; offerPath: string }>;
  searchParams: Promise<{ action?: SearchParam }>;
};

/**
 * The same digest for every offer that couldn't be read, so alerts can group them, and no stack: a
 * visitor over the API's limit makes one with each request (S-13).
 */
class OfferUnavailableError extends Error {
  readonly digest = "OFFER_UNAVAILABLE";
  constructor() {
    super("The offer couldn't be read");
    this.stack = undefined;
  }
}

type OfferLookup =
  | { status: "found"; locale: Locale; offer: OfferDetail; branch: PublicBranch }
  /** The path names another branch, so the page only goes to the offer's own. */
  | { status: "elsewhere"; locale: Locale; offer: OfferDetail }
  | { status: "unavailable"; locale: Locale };

// SCR-WC-07 (ST-066 design §4): one product or service, at the path the API's own ids and slugs
// give. Any other path to the same offer goes there once, with only a known action kept.
export default async function OfferPage({ params, searchParams }: OfferPageProps) {
  const path = await params;
  const lookup = await lookupOf(path.locale, path.branchPath, path.offerPath);
  // A 5xx, so that a crawler keeps a live page through an outage (A-9); error.tsx says it.
  if (lookup.status === "unavailable") throw new OfferUnavailableError();
  const { locale, offer } = lookup;
  const pagePath = offerPagePath(offer.branch, offer);
  const action = profileActionOf((await searchParams).action);
  if (lookup.status === "elsewhere" || `/b/${path.branchPath}/o/${path.offerPath}` !== pagePath)
    permanentRedirect(`/${locale}${pagePath}${action ? `?action=${action}` : ""}`);
  const { branch } = lookup;
  const category = await categoryOf(offer, locale);
  const now = Date.now();
  const jsonLd = offerJsonLd(offer, {
    locale,
    url: absoluteUrl(`/${locale}${pagePath}`),
    sellerUrl: absoluteUrl(profilePath(locale, branch.id, branch.slug)),
    isForSale: isForSale(branch),
    now,
  });
  return (
    <main>
      <SiteHeader locale={locale} path={pagePath} />
      <BackToResults locale={locale} />
      <OfferView
        locale={locale}
        offer={offer}
        branch={branch}
        category={category}
        now={now}
        actions={
          <ContactActions
            locale={locale}
            branchId={branch.id}
            name={shopTitleOf(branch, locale).full}
            returnPath={`/${locale}${pagePath}`}
            locationType={branch.locationType}
            isPermanentlyClosed={!isForSale(branch)}
            hasPhone={branch.hasPhone !== false}
            pendingAction={action}
          />
        }
      />
      <ReportLink locale={locale} pagePath={pagePath} />
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: jsonLdText(jsonLd) }} />
    </main>
  );
}

export async function generateMetadata({
  params,
}: Pick<OfferPageProps, "params">): Promise<Metadata> {
  const path = await params;
  const lookup = await lookupOf(path.locale, path.branchPath, path.offerPath);
  if (lookup.status !== "found") return {};
  const { locale, offer, branch } = lookup;
  return {
    metadataBase: siteUrl(),
    title: offerMetaTitle(locale, offer),
    description: offerMetaDescription(locale, offer, branch),
    alternates: pageAlternates(locale, offerPagePath(offer.branch, offer)),
    // A closed business sells nothing, so its offers leave the index at once; its profile stays for
    // 90 days (DEC-042). On purpose (design §4).
    robots: { index: isForSale(branch), follow: true },
    openGraph: { title: offer.title, type: "website", locale: locale === "kn" ? "kn_IN" : "en_IN" },
  };
}

/** The offer and the path's branch, read together and once for the page and its metadata. */
const lookupOf = cache(
  async (locale: string, branchPath: string, offerPath: string): Promise<OfferLookup> => {
    if (!isLocale(locale)) notFound();
    const branchSegment = parseBranchSegment(branchPath);
    const offerSegment = parseBranchSegment(offerPath);
    if (branchSegment === null || offerSegment === null) notFound();
    const [offerRead, branchRead] = await Promise.all([
      getPublicOffer(offerSegment.id, branchSegment.id, locale),
      getPublicBranch(branchSegment.id, locale),
    ]);
    if (offerRead.status === "notFound") notFound();
    if (offerRead.status === "unavailable") return { status: "unavailable", locale };
    const offer = offerRead.value;
    const isElsewhere = offer.branch.id !== branchSegment.id;
    const own = isElsewhere ? await getPublicBranch(offer.branch.id, locale) : branchRead;
    // A hidden business is named nowhere (S-12): not in the address a redirect would give, nor in
    // this 404's data, where Next puts a found page's metadata.
    if (own.status === "notFound") notFound();
    if (own.status === "unavailable") return { status: "unavailable", locale };
    return isElsewhere
      ? { status: "elsewhere", locale, offer }
      : { status: "found", locale, offer, branch: own.value };
  },
);

/** The labels of the offer's details; null, and the page without them, when they can't be read. */
async function categoryOf(offer: OfferDetail, locale: Locale): Promise<OfferCategory | null> {
  const answer = await getOfferCategory(offer.categoryId, locale);
  return answer.status === "found" ? answer.value : null;
}
