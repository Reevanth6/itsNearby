import type { Operator } from "@/lib/legal";

/**
 * Who runs the service and how to reach them (BUG-098, LEG-01), as the API gives it. An API older
 * than this page doesn't say, which reads as one that can't be reached.
 */
export function OperatorContact({ operator }: { operator?: Operator }) {
  if (operator === undefined)
    return <p>The company&apos;s details are unavailable right now. Please try again later.</p>;
  return (
    <address>
      <p>
        {operator.legalName}
        <br />
        Registered office: {operator.registeredOffice}
        <br />
        Company number (CIN): {operator.companyNumber}
      </p>
      <p>
        Customer care:{" "}
        <a href={`mailto:${operator.customerCareEmail}`}>{operator.customerCareEmail}</a>
        <br />
        Phone: {operator.customerCarePhone}
      </p>
    </address>
  );
}
