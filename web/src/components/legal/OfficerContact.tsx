import Link from "next/link";
import type { GrievanceOfficer } from "@/lib/legal";

/**
 * The Grievance Officer's contact (LEG-01), as the API gives it: placeholders in config until the
 * owner names the officer (design Q2). Shown on the officer page, in the Terms and in the Privacy
 * Notice.
 */
export function OfficerContact({ officer }: { officer?: GrievanceOfficer }) {
  return (
    <address>
      {officer === undefined ? (
        <p>
          The Grievance Officer&apos;s contact is unavailable right now. Please try again later.
        </p>
      ) : (
        <p>
          Grievance Officer: {officer.name}
          <br />
          Email: <a href={`mailto:${officer.email}`}>{officer.email}</a>
          {officer.postalAddress !== undefined && (
            <>
              <br />
              Address: {officer.postalAddress}
            </>
          )}
        </p>
      )}
      <p>
        You can also <Link href="/en/grievance">raise a grievance online</Link> and get a ticket
        number to follow it.
      </p>
    </address>
  );
}
