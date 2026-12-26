import type { Metadata } from "next";
import { notFound, permanentRedirect } from "next/navigation";
import { ReportForm } from "@/components/report/ReportForm";
import { SiteHeader } from "@/components/SiteHeader";
import { parseBranchSegment } from "@/lib/branch-path";
import { BRAND_NAME } from "@/lib/brand";
import { isLocale, t } from "@/lib/i18n";
import { getPublicOffer } from "@/lib/offer-page-api";
import { offerPagePath } from "@/lib/offer-path";
import { getPublicBranch, shopTitleOf } from "@/lib/profile-api";
import { canShopAnswer, OFFER_REASONS } from "@/lib/report";

type ReportPageProps = {
  params: Promise<{ locale: string; branchPath: string; offerPath: string }>;
};

// SCR-MC-11 for one product or service (ST-071 design §1).
export default async function ReportOffer({ params }: ReportPageProps) {
  const { locale, branchPath, offerPath } = await params;
  if (!isLocale(locale)) notFound();
  const branchSegment = parseBranchSegment(branchPath);
  const offerSegment = parseBranchSegment(offerPath);
  if (branchSegment === null || offerSegment === null) notFound();
  const lookup = await getPublicOffer(offerSegment.id, branchSegment.id, locale);
  if (lookup.status === "notFound") notFound();
  const branch =
    lookup.status === "found" ? await getPublicBranch(lookup.value.branch.id, locale) : lookup;
  if (branch.status === "notFound") notFound();
  const asked = `/b/${branchPath}/o/${offerPath}/report`;
  if (lookup.status === "unavailable" || branch.status === "unavailable")
    return (
      <main>
        <SiteHeader locale={locale} path={asked} />
        <p className="muted">{t(locale, "category.unavailable")}</p>
      </main>
    );
  const offer = lookup.value;
  const pagePath = offerPagePath(offer.branch, offer);
  if (asked !== `${pagePath}/report`) permanentRedirect(`/${locale}${pagePath}/report`);
  const isService = offer.serviceDetails !== null;
  return (
    <main>
      <SiteHeader locale={locale} path={asked} />
      <ReportForm
        locale={locale}
        target={{ branchId: offer.branch.id, offerId: offer.id }}
        choices={OFFER_REASONS.map((reason) => ({
          reason,
          label: t(
            locale,
            reason === "WRONG_STOCK" && isService
              ? "report.WRONG_STOCK.service"
              : `report.${reason}`,
          ),
        }))}
        canShopAnswer={canShopAnswer(branch.value)}
        about={`${offer.title}, ${shopTitleOf(branch.value, locale).full}`}
        back={{ href: `/${locale}${pagePath}`, name: offer.title }}
      />
    </main>
  );
}

/** For people, never for a search engine (02 §4.1). */
export async function generateMetadata({ params }: ReportPageProps): Promise<Metadata> {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  return {
    title: `${t(locale, "report.link")} | ${BRAND_NAME}`,
    robots: { index: false, follow: false },
  };
}
