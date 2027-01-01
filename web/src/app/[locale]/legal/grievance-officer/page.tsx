import type { Metadata } from "next";
import Link from "next/link";
import { LegalDocument } from "@/components/legal/LegalDocument";
import { OfficerContact } from "@/components/legal/OfficerContact";
import { OperatorContact } from "@/components/legal/OperatorContact";
import { BRAND_NAME } from "@/lib/brand";
import { getLegalPolicies, within } from "@/lib/legal";
import { requireEnglish } from "@/lib/legal-route";

type PageProps = { params: Promise<{ locale: string }> };

// Rendered per request through the shared 5-minute cache: a build without the API must not leave
// "unavailable" in place of the version (an unavailable answer is never cached).
export const dynamic = "force-dynamic";

export const metadata: Metadata = {
  title: `Grievance Officer · ${BRAND_NAME}`,
  alternates: { canonical: "/en/legal/grievance-officer" },
};

/** LEG-01: who handles complaints, how to reach them, and how soon they answer. */
export default async function GrievanceOfficerPage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/legal/grievance-officer");
  const legal = await getLegalPolicies();
  const found = legal.status === "found" ? legal.value : undefined;
  const periods = found?.grievancePeriods;

  return (
    <LegalDocument path="/legal/grievance-officer" title="Grievance Officer" isUnversioned>
      <p>
        If you have a complaint about {BRAND_NAME}, about content on it, or about how we handle your
        personal data, you can contact our Grievance Officer.
      </p>
      <OfficerContact officer={found?.grievanceOfficer} />
      <h2>What happens next</h2>
      <ul>
        <li>We acknowledge your complaint{within(periods?.acknowledgeWithinHours, "hour")}.</li>
        <li>
          We aim to resolve it{within(periods?.resolveWithinDays, "day")}. You see the outcome when
          you check your ticket.
        </li>
        <li>
          Keep your ticket number. You can <Link href="/en/grievance">check your ticket</Link> at
          any time with it and the email or mobile number you gave.
        </li>
      </ul>
      <h2>Who runs {BRAND_NAME}</h2>
      <OperatorContact operator={found?.operator} />
    </LegalDocument>
  );
}
