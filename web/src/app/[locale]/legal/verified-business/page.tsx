import type { Metadata } from "next";
import Link from "next/link";
import { LegalDocument } from "@/components/legal/LegalDocument";
import { BRAND_NAME } from "@/lib/brand";
import { requireEnglish } from "@/lib/legal-route";

type PageProps = { params: Promise<{ locale: string }> };

export const metadata: Metadata = {
  title: `What “Verified business” means · ${BRAND_NAME}`,
  alternates: { canonical: "/en/legal/verified-business" },
};

/**
 * BUG-101 (D012, lawyer pack 2 L-47): what was checked and what wasn't, one tap from every mark.
 * The papers are the ones a claim takes (EvidenceRules in the API).
 */
export default async function VerifiedBusinessPage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/legal/verified-business");

  return (
    <LegalDocument
      path="/legal/verified-business"
      title="What “Verified business” means"
      isUnversioned
    >
      <p>It means that we checked who runs the business. It does not mean that we recommend it.</p>
      <h2>What we check</h2>
      <ul>
        <li>
          A paper that shows who runs the business: a GST certificate, a shop and establishment
          licence, a utility bill, a trade licence or a Udyam registration.
        </li>
        <li>
          A photo of the shop front or, for a business without a shop, of its tools or its work.
        </li>
      </ul>
      <h2>When we check</h2>
      <p>
        Our staff look at these once, before the mark is given. We don&apos;t repeat the check on a
        schedule. If we find that a business isn&apos;t what it showed us, we can take it off{" "}
        {BRAND_NAME}. The mark also goes when nobody manages the business any more.
      </p>
      <h2>What we don&apos;t check</h2>
      <ul>
        <li>
          Whether the business holds the licences its trade needs. If it sent us a licence, we
          looked at it only to see who runs the business.
        </li>
        <li>The quality of its work or its goods.</li>
        <li>Its prices, stock and hours. The business gives those itself.</li>
        <li>Its address in person. We don&apos;t visit.</li>
      </ul>
      <p>Ask the business for its licence when your job needs one.</p>
      <h2>Does a business pay for it?</h2>
      <p>
        No. This mark is free. It is one of the things{" "}
        <Link href="/en/legal/how-results-are-ordered">the order of results</Link> looks at.
      </p>
      <h2>Is something wrong?</h2>
      <p>
        If a verified business isn&apos;t what it says, use “Report wrong info” on its page or{" "}
        <Link href="/en/grievance">raise a grievance</Link>.
      </p>
    </LegalDocument>
  );
}
