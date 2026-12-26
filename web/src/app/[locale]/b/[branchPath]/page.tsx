import type { Metadata } from "next";
import { notFound, permanentRedirect } from "next/navigation";
import { BackToResults } from "@/components/BackToResults";
import { ContactActions } from "@/components/profile/ContactActions";
import { ProfileOffers } from "@/components/profile/ProfileOffers";
import { ProfileView } from "@/components/profile/ProfileView";
import { ReportLink } from "@/components/report/ReportLink";
import { SiteHeader } from "@/components/SiteHeader";
import type { Lookup } from "@/lib/api";
import { branchSegment, parseBranchSegment, profilePath } from "@/lib/branch-path";
import { BRAND_NAME } from "@/lib/brand";
import { format, isLocale, t, type Locale } from "@/lib/i18n";
import { jsonLdText } from "@/lib/json-ld";
import { profileActionOf } from "@/lib/profile-action";
import { categoryName, getPublicBranch, shopTitleOf, type PublicBranch } from "@/lib/profile-api";
import { localBusinessJsonLd } from "@/lib/profile-json-ld";
import { isProfileIndexable } from "@/lib/profile-robots";
import { offersPreviewOf } from "@/lib/public-offers";
import { absoluteUrl, pageAlternates, siteUrl } from "@/lib/site";

type SearchParam = string | string[] | undefined;

type ProfilePageProps = {
  params: Promise<{ locale: string; branchPath: string }>;
  searchParams: Promise<{ action?: SearchParam }>;
};

/** Google's description limit (02 §4.2: the first 155 characters). */
const DESCRIPTION_LENGTH = 155;

// SCR-WC-05 (ST-042 design §2-§3): /{locale}/b/{business slug}-{branch id}, rendered per request
// from the guest answer cached 5 minutes (DEC-041). Another slug, or the id alone, redirects to the
// canonical path (UX-WEB-02).
export default async function BranchProfile({ params, searchParams }: ProfilePageProps) {
  const { locale, branchPath } = await params;
  const lookup = await lookupOf(locale, branchPath);
  if (lookup.status === "unavailable")
    return <Unavailable locale={lookup.locale} path={`/b/${branchPath}`} />;
  const { branch } = lookup;
  const canonicalSegment = branchSegment(branch.id, branch.slug);
  const action = profileActionOf((await searchParams).action);
  if (branchPath !== canonicalSegment) {
    // 308, which search engines treat as a 301; a pending action after sign-in survives it.
    permanentRedirect(
      `${profilePath(lookup.locale, branch.id, branch.slug)}${action ? `?action=${action}` : ""}`,
    );
  }

  const canonicalPath = `/b/${canonicalSegment}`;
  const jsonLd = localBusinessJsonLd(
    branch,
    lookup.locale,
    absoluteUrl(`/${lookup.locale}${canonicalPath}`),
  );
  return (
    <main className="shop-page">
      <SiteHeader locale={lookup.locale} path={canonicalPath} />
      <BackToResults locale={lookup.locale} />
      <ProfileView
        locale={lookup.locale}
        branch={branch}
        actions={
          <ContactActions
            locale={lookup.locale}
            branchId={branch.id}
            name={shopTitleOf(branch, lookup.locale).full}
            returnPath={`/${lookup.locale}${canonicalPath}`}
            locationType={branch.locationType}
            isPermanentlyClosed={branch.operationalStatus === "PERMANENTLY_CLOSED"}
            hasPhone={branch.hasPhone !== false}
            pendingAction={action}
          />
        }
        // DEC-073 item 3: nothing of a closed business is for sale.
        offers={
          branch.operationalStatus !== "PERMANENTLY_CLOSED" && (
            <ProfileOffers
              locale={lookup.locale}
              preview={offersPreviewOf(branch.offersPreview)}
              branch={{ id: branch.id, slug: branch.slug }}
              name={shopTitleOf(branch, lookup.locale).full}
              listPath={`/${lookup.locale}${canonicalPath}/offers`}
              isStay={branch.isStay === true}
              now={Date.now()}
            />
          )
        }
      />
      <ReportLink locale={lookup.locale} pagePath={canonicalPath} />
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: jsonLdText(jsonLd) }} />
    </main>
  );
}

export async function generateMetadata({
  params,
}: Pick<ProfilePageProps, "params">): Promise<Metadata> {
  const { locale, branchPath } = await params;
  const lookup = await lookupOf(locale, branchPath);
  if (lookup.status === "unavailable") return { robots: { index: false, follow: true } };
  const { branch } = lookup;
  const { full: name } = shopTitleOf(branch, lookup.locale);
  const primary = branch.categories[0];
  return {
    metadataBase: siteUrl(),
    title: primary
      ? format(t(lookup.locale, "profile.metaTitle"), {
          name,
          category: categoryName(primary, lookup.locale),
        })
      : `${name} | ${BRAND_NAME}`,
    description: descriptionOf(branch, lookup.locale, name),
    alternates: pageAlternates(lookup.locale, `/b/${branchSegment(branch.id, branch.slug)}`),
    robots: isProfileIndexable(branch, new Date())
      ? { index: true, follow: true }
      : { index: false, follow: true },
    // The branded generic card until providers' own photos exist (02 §4.2, ST-051); never a
    // location.
    openGraph: { title: name, type: "website", locale: lookup.locale === "kn" ? "kn_IN" : "en_IN" },
  };
}

type PageLookup =
  | { status: "found"; locale: Locale; branch: PublicBranch }
  | { status: "unavailable"; locale: Locale };

/**
 * The branch a path names, or notFound for a bad locale, a path without an id, or a branch that
 * isn't public.
 */
async function lookupOf(locale: string, branchPath: string): Promise<PageLookup> {
  if (!isLocale(locale)) notFound();
  const segment = parseBranchSegment(branchPath);
  if (segment === null) notFound();
  const answer: Lookup<PublicBranch> = await getPublicBranch(segment.id, locale);
  if (answer.status === "notFound") notFound();
  if (answer.status === "unavailable") return { status: "unavailable", locale };
  return { status: "found", locale, branch: answer.value };
}

function descriptionOf(branch: PublicBranch, locale: Locale, name: string): string {
  const description = branch.description?.trim();
  if (!description) return format(t(locale, "profile.metaDescription"), { name });
  return description.length <= DESCRIPTION_LENGTH
    ? description
    : `${description.slice(0, DESCRIPTION_LENGTH - 1).trimEnd()}…`;
}

function Unavailable({ locale, path }: { locale: Locale; path: string }) {
  return (
    <main>
      <SiteHeader locale={locale} path={path} />
      <p className="muted">{t(locale, "profile.unavailable")}</p>
    </main>
  );
}
