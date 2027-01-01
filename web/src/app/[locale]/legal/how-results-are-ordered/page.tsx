import type { Metadata } from "next";
import Link from "next/link";
import { LegalDocument } from "@/components/legal/LegalDocument";
import { BRAND_NAME } from "@/lib/brand";
import { requireEnglish } from "@/lib/legal-route";
import { RANKING_FACTORS } from "@/lib/ranking-factors";

type PageProps = { params: Promise<{ locale: string }> };

export const metadata: Metadata = {
  title: `How results are ordered · ${BRAND_NAME}`,
  alternates: { canonical: "/en/legal/how-results-are-ordered" },
};

/**
 * BUG-099 (SRCH-04, lawyer pack 2 L-40): the groups a search is listed in (01 §3.3, DEC-117,
 * DEC-110), then the five factors, heaviest first.
 */
export default async function RankingPage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/legal/how-results-are-ordered");

  return (
    <LegalDocument
      path="/legal/how-results-are-ordered"
      title="How results are ordered"
      isUnversioned
    >
      <p>
        <strong>The order can&apos;t be bought.</strong> No payment, plan or advertisement is part
        of it. When we add advertisements, each will be marked “Ad” and shown apart from the normal
        results.
      </p>
      <h2>First, by group</h2>
      <ol>
        <li>Products and services that name what you searched for.</li>
        <li>Businesses of the kind you searched for, or whose name you typed.</li>
        <li>Other products and services of that kind.</li>
        <li>Other results that match your words.</li>
        <li>Businesses that may sell it but haven&apos;t confirmed it. They are always last.</li>
      </ol>
      <p>
        If you search for a kind of shop, such as “sofa shop”, shops come first, then businesses
        that come to you, then products and services of other businesses.
      </p>
      <h2>Then, within a group</h2>
      <p>We look at five things. The first counts the most, the last the least.</p>
      <ol>
        {RANKING_FACTORS.map(({ weight, title, text, isEqualToPrevious }) => (
          <li key={weight}>
            <strong>{title}.</strong> {text}
            {isEqualToPrevious && " This counts as much as the one above it."}
          </li>
        ))}
      </ol>
      <p>When two results come out equal, the nearer one is first.</p>
      <h2>If you sort the results yourself</h2>
      <p>
        By price, products and services are listed from the lowest price. By distance, the nearest
        comes first in each group.
      </p>
      <h2>More</h2>
      <p>
        Read <Link href="/en/legal/verified-business">what “Verified business” means</Link>. If a
        result looks wrong, <Link href="/en/grievance">tell us</Link>.
      </p>
    </LegalDocument>
  );
}
