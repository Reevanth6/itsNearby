import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { StartListing } from "@/components/business/BusinessLinks";
import { SiteHeader } from "@/components/SiteHeader";
import { isLocale, t } from "@/lib/i18n";
import { shareMetadata } from "@/lib/share-metadata";
import { pageAlternates, siteUrl } from "@/lib/site";

const PATH = "/for-business";
const PROMISES = ["free", "direct", "fair", "home"] as const;
const STEPS = ["step1", "step2", "step3", "step4"] as const;

type ForBusinessProps = { params: Promise<{ locale: string }> };

/**
 * SCR-WC-13 For businesses (BUG-051): the free listing (ENT-01), that no payment changes the order
 * of results (D010), and how to start (PROV-01).
 */
export default async function ForBusiness({ params }: ForBusinessProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();

  return (
    <main className="for-business">
      <SiteHeader locale={locale} path={PATH} />

      {/* WCAG 3.1.2: English stands in for the Kannada words, so it is marked (until ST-106). */}
      <div lang="en">
        <h1>{t(locale, "business.title")}</h1>
        <p className="lead">{t(locale, "business.intro")}</p>
        <p>
          <StartListing locale={locale} />
        </p>
        <Link href="/provider" className="manage">
          {t(locale, "business.manage")}
        </Link>

        <h2>{t(locale, "business.what")}</h2>
        {/* Safari takes the list role away with the markers. */}
        <ul className="promises" role="list">
          {PROMISES.map((promise) => (
            <li key={promise} className="card-section">
              <h3>{t(locale, `business.${promise}.title`)}</h3>
              <p>{t(locale, `business.${promise}.body`)}</p>
            </li>
          ))}
        </ul>

        <h2>{t(locale, "business.how")}</h2>
        <ol className="start-steps" role="list">
          {STEPS.map((step) => (
            <li key={step}>
              <h3>{t(locale, `business.${step}.title`)}</h3>
              <p>{t(locale, `business.${step}.body`)}</p>
              {step === "step3" && <p className="muted">{t(locale, "business.step3.documents")}</p>}
            </li>
          ))}
        </ol>
        <p>
          <StartListing locale={locale} />
        </p>
      </div>
    </main>
  );
}

export async function generateMetadata({ params }: ForBusinessProps): Promise<Metadata> {
  const { locale } = await params;
  if (!isLocale(locale)) return {};
  const title = `${t(locale, "business.title")} – ${t(locale, "app.name")}`;
  return {
    metadataBase: siteUrl(),
    title,
    description: t(locale, "business.intro"),
    alternates: pageAlternates(locale, PATH),
    ...shareMetadata(locale, title),
  };
}
