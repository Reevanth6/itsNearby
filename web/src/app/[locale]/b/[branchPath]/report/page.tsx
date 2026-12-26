import type { Metadata } from "next";
import { notFound, permanentRedirect } from "next/navigation";
import { cache } from "react";
import { ReportForm } from "@/components/report/ReportForm";
import { SiteHeader } from "@/components/SiteHeader";
import type { Lookup } from "@/lib/api";
import { branchSegment, parseBranchSegment, profilePath } from "@/lib/branch-path";
import { BRAND_NAME } from "@/lib/brand";
import { isLocale, t, type Locale } from "@/lib/i18n";
import { getPublicBranch, shopTitleOf, type PublicBranch } from "@/lib/profile-api";
import { canShopAnswer, shopReasonsOf, type ReportReason } from "@/lib/report";

type ReportPageProps = { params: Promise<{ locale: string; branchPath: string }> };

// SCR-MC-11 for a shop (ST-071 design §1): the choices are drawn here from the guest answer, as
// they depend on the kind of place; the form itself runs in the browser.
export default async function ReportShop({ params }: ReportPageProps) {
  const { locale: asked, branchPath } = await params;
  const { locale, lookup } = await lookupOf(asked, branchPath);
  if (lookup.status === "unavailable")
    return (
      <main>
        <SiteHeader locale={locale} path={`/b/${branchPath}/report`} />
        <p className="muted">{t(locale, "profile.unavailable")}</p>
      </main>
    );
  const branch = lookup.value;
  const path = `/b/${branchSegment(branch.id, branch.slug)}/report`;
  if (`/b/${branchPath}/report` !== path) permanentRedirect(`/${locale}${path}`);
  return (
    <main>
      <SiteHeader locale={locale} path={path} />
      <ReportForm
        locale={locale}
        target={{ branchId: branch.id }}
        choices={shopReasonsOf(branch).map((reason) => ({
          reason,
          label: labelOf(locale, reason, branch),
        }))}
        canShopAnswer={canShopAnswer(branch)}
        about={shopTitleOf(branch, locale).full}
        back={{
          href: profilePath(locale, branch.id, branch.slug),
          name: shopTitleOf(branch, locale).full,
        }}
      />
    </main>
  );
}

/** A PG that shows only its area doesn't serve it: people live there (ST-114). */
function labelOf(locale: Locale, reason: ReportReason, branch: PublicBranch): string {
  return reason === "WRONG_COVERAGE" && branch.isStay === true
    ? t(locale, "report.WRONG_COVERAGE.stay")
    : t(locale, `report.${reason}`);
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

const lookupOf = cache(
  async (
    locale: string,
    branchPath: string,
  ): Promise<{
    locale: Locale;
    lookup: Exclude<Lookup<PublicBranch>, { status: "notFound" }>;
  }> => {
    if (!isLocale(locale)) notFound();
    const segment = parseBranchSegment(branchPath);
    if (segment === null) notFound();
    const lookup = await getPublicBranch(segment.id, locale);
    if (lookup.status === "notFound") notFound();
    return { locale, lookup };
  },
);
