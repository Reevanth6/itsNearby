import type { Metadata } from "next";
import Link from "next/link";
import { LegalDocument } from "@/components/legal/LegalDocument";
import { OfficerContact } from "@/components/legal/OfficerContact";
import { OperatorContact } from "@/components/legal/OperatorContact";
import { BRAND_NAME } from "@/lib/brand";
import { getLegalPolicies } from "@/lib/legal";
import { requireEnglish } from "@/lib/legal-route";

type PageProps = { params: Promise<{ locale: string }> };

// Rendered per request through the shared 5-minute cache, as the other legal pages.
export const dynamic = "force-dynamic";

export const metadata: Metadata = {
  title: `About and contact · ${BRAND_NAME}`,
  alternates: { canonical: "/en/legal/about" },
};

/** BUG-098 (LEG-01): who runs the service, where their office is, and how to reach them. */
export default async function AboutPage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/legal/about");
  const legal = await getLegalPolicies();
  const found = legal.status === "found" ? legal.value : undefined;

  return (
    <LegalDocument path="/legal/about" title="About and contact" isUnversioned>
      <p>
        {BRAND_NAME} helps people in Bengaluru find products, shops and services near them. It is a
        directory: we do not sell, deliver, book or take payment for anything.
      </p>
      <h2>Who runs {BRAND_NAME}</h2>
      <OperatorContact operator={found?.operator} />
      <h2>Complaints</h2>
      <OfficerContact officer={found?.grievanceOfficer} />
      <h2>How it works</h2>
      <ul className="link-list">
        <li>
          <Link href="/en/legal/how-results-are-ordered">How results are ordered</Link>
        </li>
        <li>
          <Link href="/en/legal/verified-business">What “Verified business” means</Link>
        </li>
        <li>
          <Link href="/en/legal/terms">Terms of Use</Link>
        </li>
        <li>
          <Link href="/en/legal/privacy">Privacy Notice</Link>
        </li>
      </ul>
    </LegalDocument>
  );
}
