import type { ReactNode } from "react";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import type { OfferDetail } from "@/lib/offer-detail";
import { RENTAL_PAPERS, RENTAL_TERMS } from "@/lib/rental";
import { depositText, rentalTimeText } from "@/lib/rental-text";
import { inclusionText, SHARING, sharingText, type Stay } from "@/lib/stay";

// A rental's terms on its page (ST-110, RENT-02): the shortest rental, the deposit, and what to
// bring; of a room (ST-114), first who shares it and what its rent includes. The provider's own
// texts are isolated. Nothing is booked or paid here (INV-01).

type Attributes = OfferDetail["attributes"];

type TermsProps = { locale: Locale; attributes: Attributes; stay: Stay | null };

export function RentalTerms({ locale, attributes, stay }: TermsProps) {
  const minimum = shortestRentalText(locale, attributes);
  const deposit = attributes.get(RENTAL_TERMS.deposit);
  const papers = RENTAL_PAPERS.filter((paper) => attributes.get(RENTAL_TERMS[paper]) === "true");
  const other = attributes.get(RENTAL_TERMS.bring);
  const hasBring = papers.length > 0 || other !== undefined;
  const sharing = sharingText(locale, attributes.get(SHARING));
  const included = stay?.included ?? [];
  const hasRoom = sharing !== null || included.length > 0;
  if (minimum === null && deposit === undefined && !hasBring && !hasRoom) return null;
  return (
    <section className="rental-terms">
      <h2>{t(locale, stay === null ? "offer.rental" : "stay.title")}</h2>
      <dl className="offer-facts">
        {sharing !== null && <Term label={t(locale, "stay.sharing")}>{sharing}</Term>}
        {included.length > 0 && (
          <Term label={t(locale, "stay.included")}>
            <ul>
              {included.map((inclusion) => (
                <li key={inclusion}>{inclusionText(locale, inclusion)}</li>
              ))}
            </ul>
          </Term>
        )}
        {minimum !== null && (
          <Term label={t(locale, stay === null ? "offer.rental.minimum" : "stay.shortest")}>
            {minimum}
          </Term>
        )}
        {deposit !== undefined && (
          <Term label={t(locale, "offer.rental.deposit")}>
            <bdi>{depositText(deposit)}</bdi>
            <span className="muted">{t(locale, depositNoteOf(stay))}</span>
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

/** Who the deposit goes to: only a PG is asked who can stay, a service apartment isn't. */
function depositNoteOf(stay: Stay | null): CopyKey {
  if (stay === null) return "offer.rental.depositNote";
  return stay.guests === null ? "stay.hostDepositNote" : "stay.depositNote";
}

function Term({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}

/** Its shortest rental in words; null when it has none we can read. */
export const shortestRentalText = (locale: Locale, attributes: Attributes): string | null =>
  rentalTimeText(
    locale,
    Number(attributes.get(RENTAL_TERMS.minimum)),
    attributes.get(RENTAL_TERMS.minimumPeriod) ?? "",
  );
