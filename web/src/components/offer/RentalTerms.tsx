import type { ReactNode } from "react";
import { t, type Locale } from "@/lib/i18n";
import type { OfferDetail } from "@/lib/offer-detail";
import { isRentPeriod, RENTAL_PAPERS, RENTAL_TERMS } from "@/lib/rental";

// A rental's terms on its page (ST-110, RENT-02): the shortest rental, the deposit, and what to
// bring. The provider's own texts are isolated. Nothing is booked or paid here (INV-01).

type Attributes = OfferDetail["attributes"];

export function RentalTerms({ locale, attributes }: { locale: Locale; attributes: Attributes }) {
  const minimum = shortestRentalText(locale, attributes);
  const deposit = attributes.get(RENTAL_TERMS.deposit);
  const papers = RENTAL_PAPERS.filter((paper) => attributes.get(RENTAL_TERMS[paper]) === "true");
  const other = attributes.get(RENTAL_TERMS.bring);
  const hasBring = papers.length > 0 || other !== undefined;
  if (minimum === null && deposit === undefined && !hasBring) return null;
  return (
    <section className="rental-terms">
      <h2>{t(locale, "offer.rental")}</h2>
      <dl className="offer-facts">
        {minimum !== null && <Term label={t(locale, "offer.rental.minimum")}>{minimum}</Term>}
        {deposit !== undefined && (
          <Term label={t(locale, "offer.rental.deposit")}>
            <bdi>{deposit}</bdi>
            <span className="muted">{t(locale, "offer.rental.depositNote")}</span>
          </Term>
        )}
        {hasBring && (
          <Term label={t(locale, "offer.rental.bring")}>
            <ul>
              {papers.map((paper) => (
                <li key={paper}>{t(locale, `offer.rental.${paper}`)}</li>
              ))}
              {other !== undefined && (
                <li>
                  <bdi>{other}</bdi>
                </li>
              )}
            </ul>
          </Term>
        )}
      </dl>
    </section>
  );
}

function Term({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}

/** "1 day", "2 weeks"; null without a whole number and a period we know. */
export function shortestRentalText(locale: Locale, attributes: Attributes): string | null {
  const count = Number(attributes.get(RENTAL_TERMS.minimum));
  const unit = attributes.get(RENTAL_TERMS.minimumPeriod)?.toLowerCase() ?? "";
  if (!Number.isInteger(count) || count < 1 || !isRentPeriod(unit)) return null;
  return new Intl.NumberFormat(locale === "kn" ? "kn-IN" : "en-IN", {
    style: "unit",
    unit,
    unitDisplay: "long",
  }).format(count);
}
