import Link from "next/link";
import { BRAND_NAME } from "@/lib/brand";
import type { Policy } from "@/lib/legal";

type LegalDocumentProps = {
  title: string;
  /** The version the API gives; undefined when the API couldn't be reached or has no such policy. */
  policy?: Policy;
  /** True for a page that has no version of its own (the Grievance Officer page). */
  isUnversioned?: boolean;
  children: React.ReactNode;
};

/** "2026-12-01" as "1 December 2026", the date as written, with no time zone shift. */
export function formatEffectiveDate(isoDate: string): string {
  const [year, month, day] = isoDate.split("-").map(Number);
  return new Intl.DateTimeFormat("en-IN", { dateStyle: "long", timeZone: "UTC" }).format(
    new Date(Date.UTC(year, month - 1, day)),
  );
}

function VersionLine({ policy }: { policy?: Policy }) {
  if (policy === undefined) {
    return <p>Version details are unavailable right now. Please try again later.</p>;
  }
  return (
    <p>
      Version {policy.version}
      {policy.effectiveDate === null
        ? ", not yet in effect"
        : `, in effect from ${formatEffectiveDate(policy.effectiveDate)}`}
    </p>
  );
}

/**
 * A legal page (ST-080 design §2, LEG-04): English only in R0 (Kannada deferred, DEC-047), marked as
 * a draft until the lawyer's review (launch C1), with the version and effective date from the API.
 */
export function LegalDocument({
  title,
  policy,
  isUnversioned = false,
  children,
}: LegalDocumentProps) {
  return (
    <main>
      <article aria-labelledby="legal-title">
        <h1 id="legal-title">{title}</h1>
        <p role="note">
          <strong>Draft: legal review pending.</strong> This text may change before {BRAND_NAME}{" "}
          opens to the public.
        </p>
        {isUnversioned ? null : <VersionLine policy={policy} />}
        {children}
      </article>
      <nav aria-label="Legal" className="legal-links">
        <ul>
          <li>
            <Link href="/en/legal/terms">Terms of Use</Link>
          </li>
          <li>
            <Link href="/en/legal/privacy">Privacy Notice</Link>
          </li>
          <li>
            <Link href="/en/legal/grievance-officer">Grievance Officer</Link>
          </li>
          <li>
            <Link href="/en/grievance">Raise a grievance or check a ticket</Link>
          </li>
        </ul>
      </nav>
    </main>
  );
}
