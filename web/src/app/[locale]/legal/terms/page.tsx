import type { Metadata } from "next";
import Link from "next/link";
import { LegalDocument } from "@/components/legal/LegalDocument";
import { OfficerContact } from "@/components/legal/OfficerContact";
import { OperatorContact } from "@/components/legal/OperatorContact";
import { BRAND_NAME } from "@/lib/brand";
import { getLegalPolicies, policyOf, within } from "@/lib/legal";
import { requireEnglish } from "@/lib/legal-route";

type PageProps = { params: Promise<{ locale: string }> };

// Rendered per request through the shared 5-minute cache: a build without the API must not leave
// "unavailable" in place of the version (an unavailable answer is never cached).
export const dynamic = "force-dynamic";

export const metadata: Metadata = {
  title: `Terms of Use · ${BRAND_NAME}`,
  alternates: { canonical: "/en/legal/terms" },
};

/** LEG-04 Terms of Use: a draft for the lawyer's review (launch C1). */
export default async function TermsPage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/legal/terms");
  const legal = await getLegalPolicies();
  const found = legal.status === "found" ? legal.value : undefined;
  const periods = found?.grievancePeriods;

  return (
    <LegalDocument
      path="/legal/terms"
      title="Terms of Use"
      policy={found && policyOf(found, "TERMS")}
    >
      <h2>What {BRAND_NAME} is</h2>
      <p>
        {BRAND_NAME} helps people in Bengaluru find products, shops and services near them. It is a
        directory: we do not sell, deliver, book or take payment for anything. Any deal you make is
        between you and the business.
      </p>
      <h2>Who runs {BRAND_NAME}</h2>
      <OperatorContact operator={found?.operator} />
      <h2>Who can use it</h2>
      <p>
        Anyone can search and view listings without an account. To create an account, call or get
        directions you must be 18 or older and agree to these Terms and the{" "}
        <Link href="/en/legal/privacy">Privacy Notice</Link>.
      </p>
      <h2>Listings and what they claim</h2>
      <ul>
        <li>
          Businesses add and keep their own details. “Verified business” means we checked who runs
          the business, not its trade licences, its prices or the quality of its work.{" "}
          <Link href="/en/legal/verified-business">What we check</Link>.
        </li>
        <li>
          Payment never changes the order of results.{" "}
          <Link href="/en/legal/how-results-are-ordered">How results are ordered</Link>.
        </li>
        <li>
          Prices, stock and services show when the business last confirmed them. Check with the
          business before you go.
        </li>
        <li>
          &quot;May sell this&quot; results are businesses of a matching kind that have not
          confirmed the item.
        </li>
      </ul>
      <h2>What you must not do</h2>
      <ul>
        <li>post false, misleading, unlawful or someone else&apos;s content;</li>
        <li>claim a business you don&apos;t own or aren&apos;t allowed to manage;</li>
        <li>copy the directory in bulk, or try to get around our limits or security.</li>
      </ul>
      <p>
        We may remove content or suspend an account that breaks these rules, and we record the
        reason. You can complain about it to the Grievance Officer.
      </p>
      <h2>Complaints</h2>
      <p>
        You can complain about content, an account or how we handled your data. Our Grievance
        Officer acknowledges a complaint{within(periods?.acknowledgeWithinHours, "hour")} and aims
        to resolve it{within(periods?.resolveWithinDays, "day")}.
      </p>
      <OfficerContact officer={found?.grievanceOfficer} />
      <h2>Changes to these Terms</h2>
      <p>
        When we change these Terms we publish a new version with its date. If the change affects
        your rights, we ask you to agree again before you carry on signed in.
      </p>
      <h2>Law</h2>
      <p>These Terms are governed by the laws of India. Courts in Bengaluru have jurisdiction.</p>
    </LegalDocument>
  );
}
