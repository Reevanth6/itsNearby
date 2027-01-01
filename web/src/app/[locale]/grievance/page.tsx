import type { Metadata } from "next";
import Link from "next/link";
import { ForOnePerson } from "@/components/ForOnePerson";
import { SiteHeader } from "@/components/SiteHeader";
import { BRAND_NAME } from "@/lib/brand";
import { getLegalPolicies, within } from "@/lib/legal";
import { requireEnglish } from "@/lib/legal-route";
import { GrievanceForm } from "./GrievanceForm";
import { TicketStatus } from "./TicketStatus";

type PageProps = { params: Promise<{ locale: string }> };

// Rendered per request through the shared 5-minute cache, as the legal pages are: a build without
// the API must not leave the page without its periods.
export const dynamic = "force-dynamic";

// The form is for people, not crawlers (02 §4.1); the legal pages are the indexable ones.
export const metadata: Metadata = {
  title: `Raise or check a grievance · ${BRAND_NAME}`,
  robots: { index: false, follow: true },
};

/** LEG-01, API-70.12: raise a grievance, or check one with its ticket number. English only in R0. */
export default async function GrievancePage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/grievance");
  const legal = await getLegalPolicies();
  const periods = legal.status === "found" ? legal.value.grievancePeriods : undefined;

  return (
    <main>
      {/* It restores a session, so the form knows that the account is a way to reply. */}
      <SiteHeader locale="en" path="/grievance" />
      <h1>Raise or check a grievance</h1>
      <p>
        Tell us about a problem with a listing, a photo, an account or your personal data. Our{" "}
        <Link href="/en/legal/grievance-officer">Grievance Officer</Link> acknowledges it
        {within(periods?.acknowledgeWithinHours, "hour")} and aims to resolve it
        {within(periods?.resolveWithinDays, "day")}.
      </p>
      <ForOnePerson>
        <GrievanceForm />
        <TicketStatus />
      </ForOnePerson>
    </main>
  );
}
