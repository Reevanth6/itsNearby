import { format, t, type Locale } from "@/lib/i18n";
import { getLegalPolicies } from "@/lib/legal";

/**
 * The company's name and customer care, at the foot of every customer page (BUG-098). Drawn in a
 * Suspense of its own, so that no page waits for it, and left empty when the API doesn't say: the
 * link to "About and contact" stands beside it either way.
 */
export async function OperatorLine({ locale }: { locale: Locale }) {
  const legal = await getLegalPolicies();
  const operator = legal.status === "found" ? legal.value.operator : undefined;
  if (operator === undefined) return null;
  return (
    <>
      {format(t(locale, "legal.runBy"), { name: operator.legalName })} ·{" "}
      <a href={`mailto:${operator.customerCareEmail}`}>{operator.customerCareEmail}</a>
    </>
  );
}
